using System.Numerics;
using System.Security.Cryptography;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Spectra;

namespace ModalTesting.Numerics.Signals;

public sealed class SignalImpactAnalyzer
{
    public async Task<SignalImpactReview> DetectAsync(ISignalReader reader, SignalAnalysisOptions options, IReadOnlyList<int> responses,
        SignalImpactSettings settings, CancellationToken token = default, IProgress<SignalOperationProgress>? progress = null)
    {
        Validate(reader, options, responses, settings);
        var scale = options.Calibrations!.ForChannel(options.Channel).ScalePerVolt();
        if (settings.TriggerNewtons >= reader.Header.Channels[options.Channel].RangeVolts * scale)
            throw new ArgumentException("力触发阈值必须小于参考通道的量程。");
        var quietNeeded = Math.Max(1, (int)Math.Ceiling(.003 * reader.Header.ActualRateHz));
        var quiet = quietNeeded; var armed = true; var previous = double.NegativeInfinity;
        var hits = new List<(long Trigger, int Extra)>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (long offset = 0; offset < options.SampleCount;)
        {
            token.ThrowIfCancellationRequested();
            var count = (int)Math.Min(16384, options.SampleCount - offset);
            var block = await reader.ReadChannelAsync(options.Channel, options.StartSample + offset, count, token).ConfigureAwait(false);
            if (block.Length != count) throw new InvalidDataException("信号读取长度不匹配。");
            for (var i = 0; i < count; i++)
            {
                var value = block[i] * scale;
                if (!double.IsFinite(value)) throw new ArgumentException("信号或换算超出有限范围。");
                if (value < settings.TriggerNewtons * .2) { quiet = Math.Min(quiet + 1, quietNeeded); if (quiet >= quietNeeded) armed = true; }
                else quiet = 0;
                if (armed && previous < settings.TriggerNewtons && value >= settings.TriggerNewtons)
                {
                    var trigger = options.StartSample + offset + i;
                    if (hits.Count > 0 && trigger - hits[^1].Trigger < options.SegmentLength)
                        hits[^1] = (hits[^1].Trigger, hits[^1].Extra + 1);
                    else
                    {
                        if (hits.Count == SignalImpactReview.MaximumCandidates) throw new ArgumentException("候选超过 100 次，请缩小时间选区后重新识别；本次未保留部分结果。");
                        hits.Add((trigger, 0));
                    }
                    armed = false; quiet = 0;
                }
                previous = value;
            }
            offset += count;
            if (clock.ElapsedMilliseconds >= 100 || offset == options.SampleCount)
            { progress?.Report(new("扫描力信号", offset, options.SampleCount, "样本")); clock.Restart(); }
        }
        var candidates = new List<SignalImpactCandidate>(); var channels = new[] { options.Channel }.Concat(responses).ToArray();
        foreach (var hit in hits)
        {
            token.ThrowIfCancellationRequested();
            var start = hit.Trigger - settings.PreTriggerSamples;
            var values = start < options.StartSample || start > options.StartSample + options.SampleCount - options.SegmentLength
                ? null : await ReadAsync(reader, channels, start, options.SegmentLength, token).ConfigureAwait(false);
            var candidate = EvaluateCandidate(reader.Header, settings, channels, hit.Trigger, hit.Extra, values);
            candidates.Add(candidate); progress?.Report(new("检查敲击质量", candidates.Count, hits.Count, "次"));
        }
        token.ThrowIfCancellationRequested();
        return new(settings, responses, candidates);
    }

    // Shared by recorded and streaming capture, so acceptance has the same numerical meaning.
    internal static SignalImpactCandidate EvaluateCandidate(SignalHeader header, SignalImpactSettings settings,
        IReadOnlyList<int> channels, long trigger, int extra, double[][]? values)
    {
        var flags = extra > 0 ? SignalImpactFlags.DoubleImpact : SignalImpactFlags.None;
        var tail = 0d; var pre = 0d; var hash = new string('0', 64);
        if (values is null) flags |= SignalImpactFlags.Incomplete;
        else
        {
            hash = Hash(values);
            for (var c = 0; c < channels.Count; c++)
            {
                if (values[c].Any(v => SignalQuality.TriggersH1RangeScreen(v, header.Channels[channels[c]].RangeVolts))) flags |= SignalImpactFlags.Overload;
                var mean = values[c].Take(settings.PreTriggerSamples).Average();
                var peak = values[c].Max(v => Math.Abs(v - mean));
                var tailLength = Math.Max(8, values[c].Length / 10);
                var tailRatio = peak == 0 ? 0 : Math.Sqrt(values[c].TakeLast(tailLength).Average(v => Math.Pow((v - mean) / peak, 2)));
                var preRatio = peak == 0 ? 0 : Math.Sqrt(values[c].Take(settings.PreTriggerSamples).Average(v => Math.Pow((v - mean) / peak, 2)));
                tail = Math.Max(tail, tailRatio); pre = Math.Max(pre, preRatio);
            }
            if (tail > settings.TailRatioLimit) flags |= SignalImpactFlags.Tail;
            if (pre > settings.PreTriggerRatioLimit) flags |= SignalImpactFlags.PreTrigger;
        }
        var candidate = new SignalImpactCandidate(trigger, extra, flags, tail, pre, hash, ImpactDecision.Pending, "");
        return flags == SignalImpactFlags.None ? candidate : candidate with { Decision = ImpactDecision.Rejected, Reason = "自动排除：" + candidate.Quality };
    }

    public async Task<IReadOnlyList<SignalTransferSpectrum>> AnalyzeAsync(ISignalReader reader, SignalAnalysisOptions options,
        SignalImpactReview review, CancellationToken token = default, IProgress<SignalOperationProgress>? progress = null)
    {
        Validate(reader, options, review.Responses, review.Settings); review.Validate(options, reader.Header.Channels.Count);
        if (review.AcceptedCount == 0) throw new ArgumentException("请先复核并接受至少一次敲击。");
        var channels = new[] { options.Channel }.Concat(review.Responses).ToArray();
        var n = options.SegmentLength; var bins = n / 2 + 1; var count = 0;
        var force = new double[bins]; var power = review.Responses.Select(_ => new double[bins]).ToArray(); var cross = review.Responses.Select(_ => new Complex[bins]).ToArray();
        var hashes = review.Responses.Select(_ => IncrementalHash.CreateHash(HashAlgorithmName.SHA256)).ToArray();
        try
        {
            foreach (var candidate in review.Candidates.Where(c => c.Decision == ImpactDecision.Accepted))
            {
                token.ThrowIfCancellationRequested();
                var raw = await ReadAsync(reader, channels, candidate.TriggerSample - review.Settings.PreTriggerSamples, n, token).ConfigureAwait(false);
                if (Hash(raw) != candidate.SampleFingerprint) throw new InvalidDataException("敲击原始片段已改变，请重新识别和复核。");
                var fft = new Complex[channels.Length][];
                for (var c = 0; c < channels.Length; c++)
                {
                    var calibration = options.Calibrations!.ForChannel(channels[c]);
                    if (calibration.Kind == SignalSensorKind.Acceleration) calibration = calibration with { OutputUnit = SignalOutputUnit.MetresPerSecondSquared };
                    var scale = calibration.ScalePerVolt(); var mean = raw[c].Take(review.Settings.PreTriggerSamples).Average();
                    fft[c] = FourierTransform.Forward(raw[c].Select(v => (v - mean) * scale).ToArray(), token);
                }
                var bytes = new byte[16];
                for (var j = 0; j < n; j++)
                {
                    System.Buffers.Binary.BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(0, 8), raw[0][j]);
                    for (var c = 1; c < channels.Length; c++)
                    { System.Buffers.Binary.BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(8, 8), raw[c][j]); hashes[c - 1].AppendData(bytes); }
                }
                count++;
                for (var k = 0; k < bins; k++)
                {
                    var scale = (k == 0 || k == n / 2 ? 1d : 2d) / (reader.Header.ActualRateHz * n); var f = fft[0][k];
                    force[k] += (f.Magnitude * f.Magnitude * scale - force[k]) / count;
                    for (var c = 0; c < review.Responses.Count; c++)
                    {
                        var y = fft[c + 1][k]; power[c][k] += (y.Magnitude * y.Magnitude * scale - power[c][k]) / count;
                        cross[c][k] += (Complex.Conjugate(f) * y * scale - cross[c][k]) / count;
                    }
                }
                progress?.Report(new("敲击谱平均", count, review.AcceptedCount, "次"));
            }
            token.ThrowIfCancellationRequested();
            return review.Responses.Select((c, i) => new SignalTransferSpectrum(new(reader.Header, reader.Footer, options, c,
                Convert.ToHexString(hashes[i].GetHashAndReset()), 0, 0, review),
                Enumerable.Range(0, bins).Select(k => new SpectralDensity(force[k], power[i][k], cross[i][k])))).ToArray();
        }
        finally { foreach (var hash in hashes) hash.Dispose(); }
    }

    public static async Task<double[][]> ReadAsync(ISignalReader reader, IReadOnlyList<int> channels, long start, int count, CancellationToken token)
    {
        var values = new double[channels.Count][];
        for (var c = 0; c < channels.Count; c++)
        {
            values[c] = new double[count];
            for (var offset = 0; offset < count; offset += 16384)
            {
                token.ThrowIfCancellationRequested(); var length = Math.Min(16384, count - offset);
                var block = await reader.ReadChannelAsync(channels[c], start + offset, length, token).ConfigureAwait(false);
                if (block.Length != length || block.Any(v => !double.IsFinite(v))) throw new InvalidDataException("敲击原始数据无效。");
                Array.Copy(block, 0, values[c], offset, length);
            }
        }
        return values;
    }
    public static string Hash(double[][] values)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); var bytes = new byte[8];
        foreach (var channel in values) foreach (var v in channel)
        { System.Buffers.Binary.BinaryPrimitives.WriteDoubleLittleEndian(bytes, v); hash.AppendData(bytes); }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
    private static void Validate(ISignalReader reader, SignalAnalysisOptions options, IReadOnlyList<int> responses, SignalImpactSettings settings)
    {
        options.Validate(reader.SampleCount, reader.Header.Channels.Count); settings.Validate(options);
        if (responses.Count == 0 || responses.Distinct().Count() != responses.Count || (long)responses.Count * (options.SegmentLength / 2 + 1) > 200_000)
            throw new ArgumentException("请选择不同的响应通道；总谱点数最多 20 万。");
        foreach (var response in responses) new SignalTransferSource(reader.Header, reader.Footer, options, response, new string('0', 64), 0, 0).Validate();
    }
}
