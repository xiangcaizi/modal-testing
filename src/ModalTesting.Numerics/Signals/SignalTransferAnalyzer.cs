using System.Numerics;
using System.Security.Cryptography;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Spectra;

namespace ModalTesting.Numerics.Signals;

public sealed class SignalTransferAnalyzer
{
    public async Task<IReadOnlyList<SignalTransferSpectrum>> AnalyzeAsync(ISignalReader reader, SignalAnalysisOptions options,
        IReadOnlyList<int> responses, CancellationToken token = default, IProgress<SignalOperationProgress>? progress = null)
    {
        options.Validate(reader.SampleCount, reader.Header.Channels.Count);
        if (responses.Count == 0 || responses.Distinct().Count() != responses.Count || (long)responses.Count * (options.SegmentLength / 2 + 1) > 200_000)
            throw new ArgumentException("请选择不同的响应通道；本轮总谱点数最多 20 万，请减少响应数或分段点数。");
        foreach (var response in responses)
            new SignalTransferSource(reader.Header, reader.Footer, options, response, new string('0', 64), 0, 0).Validate();
        var channels = new[] { options.Channel }.Concat(responses).ToArray();
        var scales = channels.Select(c => options.Calibrations!.ForChannel(c)).Select(c =>
            (c.Kind == SignalSensorKind.Acceleration ? c with { OutputUnit = SignalOutputUnit.MetresPerSecondSquared } : c).ScalePerVolt()).ToArray();
        var n = options.SegmentLength; var fs = reader.Header.ActualRateHz; var bins = n / 2 + 1;
        var hop = n * (100 - options.OverlapPercent) / 100; var overlap = n - hop;
        var window = Enumerable.Range(0, n).Select(i => options.Window == SignalWindow.Hann ? .5 - .5 * Math.Cos(2 * Math.PI * i / n) : 1d).ToArray();
        var energy = window.Sum(w => w * w);
        var segments = channels.Select(_ => new double[n]).ToArray(); var input = new double[n];
        var force = new double[bins]; var power = responses.Select(_ => new double[bins]).ToArray(); var cross = responses.Select(_ => new Complex[bins]).ToArray();
        var overloads = new long[channels.Length]; long averages = 0; var cursor = 0;
        using var hashes = new PairHashes(responses.Count);
        var hashBytes = new byte[16];
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (long offset = 0; offset < options.SampleCount;)
        {
            token.ThrowIfCancellationRequested();
            var count = (int)Math.Min(16384, options.SampleCount - offset);
            var blocks = new double[channels.Length][];
            for (var c = 0; c < channels.Length; c++)
            {
                blocks[c] = await reader.ReadChannelAsync(channels[c], options.StartSample + offset, count, token).ConfigureAwait(false);
                if (blocks[c].Length != count) throw new InvalidDataException("信号读取长度不匹配。");
            }
            for (var i = 0; i < count; i++)
            {
                for (var c = 0; c < channels.Length; c++)
                {
                    var voltage = blocks[c][i]; var value = voltage * scales[c];
                    if (!double.IsFinite(value)) throw new ArgumentException("信号或换算超出有限数值范围。");
                    if (SignalQuality.TriggersH1RangeScreen(voltage, reader.Header.Channels[channels[c]].RangeVolts)) overloads[c]++;
                    System.Buffers.Binary.BinaryPrimitives.WriteDoubleLittleEndian(hashBytes.AsSpan(c == 0 ? 0 : 8, 8), voltage);
                    if (c > 0) hashes.Items[c - 1].AppendData(hashBytes);
                    segments[c][cursor] = value;
                }
                cursor++;
                if (cursor != n) continue;
                token.ThrowIfCancellationRequested();
                var fft = new Complex[channels.Length][];
                for (var c = 0; c < channels.Length; c++)
                {
                    var mean = options.RemoveMean ? segments[c].Average() : 0;
                    for (var j = 0; j < n; j++) input[j] = (segments[c][j] - mean) * window[j];
                    fft[c] = FourierTransform.Forward(input, token);
                }
                averages++;
                for (var k = 0; k < bins; k++)
                {
                    var scale = (k == 0 || k == n / 2 ? 1d : 2d) / (fs * energy);
                    var f = fft[0][k];
                    force[k] += (f.Magnitude * f.Magnitude * scale - force[k]) / averages;
                    for (var c = 0; c < responses.Count; c++)
                    {
                        var y = fft[c + 1][k];
                        power[c][k] += (y.Magnitude * y.Magnitude * scale - power[c][k]) / averages;
                        cross[c][k] += (Complex.Conjugate(f) * y * scale - cross[c][k]) / averages;
                    }
                }
                foreach (var segment in segments) Array.Copy(segment, hop, segment, 0, overlap);
                cursor = overlap;
            }
            offset += count;
            if (clock.ElapsedMilliseconds >= 100 || offset == options.SampleCount)
            { progress?.Report(new("计算多响应 H1", offset, options.SampleCount, "样本")); clock.Restart(); }
        }
        token.ThrowIfCancellationRequested();
        var fingerprints = hashes.Items.Select(h => Convert.ToHexString(h.GetHashAndReset())).ToArray();
        return Array.AsReadOnly(responses.Select((c, i) => new SignalTransferSpectrum(
            new(reader.Header, reader.Footer, options, c, fingerprints[i], overloads[0], overloads[i + 1]),
            Enumerable.Range(0, bins).Select(k => new SpectralDensity(force[k], power[i][k], cross[i][k])))).ToArray());
    }
    private sealed class PairHashes(int count) : IDisposable
    {
        public IncrementalHash[] Items { get; } = Enumerable.Range(0, count).Select(_ => IncrementalHash.CreateHash(HashAlgorithmName.SHA256)).ToArray();
        public void Dispose() { foreach (var hash in Items) hash.Dispose(); }
    }
}
