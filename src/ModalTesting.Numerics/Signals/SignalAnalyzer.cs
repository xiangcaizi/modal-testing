using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Spectra;

namespace ModalTesting.Numerics.Signals;

public sealed class SignalAnalyzer
{
    public async Task<SignalAnalysisResult> AnalyzeAsync(ISignalReader reader, SignalAnalysisOptions options,
        CancellationToken token = default, IProgress<SignalOperationProgress>? progress = null)
    {
        options.Validate(reader.SampleCount, reader.Header.Channels.Count);
        progress?.Report(new("计算统计量与频谱", 0, options.SampleCount, "样本"));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var scale = options.CalibrationForChannel().ScalePerVolt();
        var n = options.SegmentLength; var fs = reader.Header.ActualRateHz;
        var overlap = n * options.OverlapPercent / 100; var hop = n - overlap;
        var window = Enumerable.Range(0, n).Select(i => options.Window == SignalWindow.Hann ? .5 - .5 * Math.Cos(2 * Math.PI * i / n) : 1d).ToArray();
        var windowSum = window.Sum(); var energy = window.Sum(x => x * x);
        var segment = new double[n]; var input = new double[n]; var cursor = 0;
        var density = new double[n / 2 + 1]; var amplitude = new double[density.Length];
        long seen = 0, averages = 0; double mean = 0, m2 = 0, meanSquare = 0, minimum = double.PositiveInfinity, maximum = double.NegativeInfinity;
        var bins = new EnvelopeBin[1500];
        var quality = new SignalQualityAccumulator(reader.Header.Channels[options.Channel].RangeVolts);
        for (long offset = 0; offset < options.SampleCount;)
        {
            token.ThrowIfCancellationRequested();
            var count = (int)Math.Min(65536, options.SampleCount - offset);
            var values = await reader.ReadChannelAsync(options.Channel, options.StartSample + offset, count, token).ConfigureAwait(false);
            if (values.Length != count) throw new InvalidDataException("信号读取长度不匹配。");
            foreach (var voltage in values)
            {
                quality.Add(voltage, options.StartSample + seen);
                var value = voltage * scale;
                if (!double.IsFinite(value)) throw new ArgumentException("原始信号或灵敏度换算结果超出有限数值范围。");
                var bin = (int)(seen * (double)bins.Length / options.SampleCount);
                bins[bin].Add(options.StartSample + seen, value);
                seen++; var delta = value - mean; mean += delta / seen; m2 += delta * (value - mean);
                meanSquare += (value * value - meanSquare) / seen;
                minimum = Math.Min(minimum, value); maximum = Math.Max(maximum, value);
                segment[cursor++] = value;
                if (cursor != n) continue;
                token.ThrowIfCancellationRequested();
                var center = options.RemoveMean ? segment.Average() : 0;
                for (var i = 0; i < n; i++) input[i] = (segment[i] - center) * window[i];
                var fft = FourierTransform.Forward(input, token);
                for (var k = 0; k < density.Length; k++)
                {
                    var factor = k == 0 || k == n / 2 ? 1d : 2d;
                    var magnitude = fft[k].Magnitude;
                    var estimate = factor * magnitude * magnitude / (fs * energy);
                    density[k] += (estimate - density[k]) / (averages + 1);
                    if (averages == 0) amplitude[k] = factor * magnitude / windowSum;
                }
                averages++;
                Array.Copy(segment, hop, segment, 0, overlap); cursor = overlap;
            }
            offset += count;
            if (clock.ElapsedMilliseconds >= 100 || offset == options.SampleCount)
            {
                progress?.Report(new("计算统计量与频谱", offset, options.SampleCount, "样本")); clock.Restart();
            }
        }
        token.ThrowIfCancellationRequested();
        if (!double.IsFinite(meanSquare) || !double.IsFinite(m2) || density.Any(x => !double.IsFinite(x)))
            throw new ArgumentException("信号数值超出计算范围。");
        var points = new List<SignalTimePoint>(3000);
        foreach (var bin in bins)
        {
            if (!bin.Used) continue;
            if (bin.MinAt <= bin.MaxAt) { points.Add(new(bin.MinAt / fs, bin.Min)); if (bin.MaxAt != bin.MinAt) points.Add(new(bin.MaxAt / fs, bin.Max)); }
            else { points.Add(new(bin.MaxAt / fs, bin.Max)); points.Add(new(bin.MinAt / fs, bin.Min)); }
        }
        var spectrum = Enumerable.Range(0, density.Length).Select(k => new SignalSpectrumPoint(k * fs / n,
            amplitude[k], density[k] * fs * energy / (windowSum * windowSum), density[k])).ToArray();
        return new(reader.Header, reader.Footer, options, new(seen, mean, minimum, maximum, Math.Sqrt(Math.Max(0, meanSquare)), Math.Sqrt(Math.Max(0, m2 / seen))),
            points.AsReadOnly(), Array.AsReadOnly(spectrum), averages, options.SampleCount - (n + (averages - 1) * hop), quality.Finish());
    }

    private struct EnvelopeBin
    {
        public bool Used;
        public double Min, Max;
        public long MinAt, MaxAt;
        public void Add(long index, double value)
        {
            if (!Used || value < Min) { Min = value; MinAt = index; }
            if (!Used || value > Max) { Max = value; MaxAt = index; }
            Used = true;
        }
    }
}
