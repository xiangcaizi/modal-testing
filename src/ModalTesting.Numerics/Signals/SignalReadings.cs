using ModalTesting.Core.Signals;

namespace ModalTesting.Numerics.Signals;

internal sealed class SignalQualityAccumulator(double rangeVolts)
{
    private long count, near, overload, peakSample;
    private long? firstOverload, lastOverload;
    private long h1Screen;
    private long? firstH1Screen, lastH1Screen;
    private double minimum = double.PositiveInfinity, maximum = double.NegativeInfinity, peak, mean, m2;
    public void Add(double volts, long sample)
    {
        if (!double.IsFinite(volts)) throw new ArgumentException("原始电压须为有限数值。");
        if (count == 0 || Math.Abs(volts) > peak) { peak = Math.Abs(volts); peakSample = sample; }
        minimum = Math.Min(minimum, volts); maximum = Math.Max(maximum, volts);
        count++; var delta = volts - mean; mean += delta / count; m2 += delta * (volts - mean);
        if (Math.Abs(volts) >= rangeVolts * SignalQuality.NearLimitFraction) near++;
        if (SignalQuality.TriggersH1RangeScreen(volts, rangeVolts)) { h1Screen++; firstH1Screen ??= sample; lastH1Screen = sample; }
        if (Math.Abs(volts) >= rangeVolts) { overload++; firstOverload ??= sample; lastOverload = sample; }
    }
    public SignalQuality Finish()
    {
        if (count == 0 || !double.IsFinite(mean) || !double.IsFinite(m2)) throw new ArgumentException("原始电压超出质量统计范围。");
        return new(count, rangeVolts, minimum, maximum, mean, Math.Sqrt(Math.Max(0, m2 / count)), peak, peakSample,
            near, overload, firstOverload, lastOverload)
        { H1RangeScreenCount = h1Screen, FirstH1RangeScreenSample = firstH1Screen, LastH1RangeScreenSample = lastH1Screen };
    }
}

public static class SignalReadings
{
    public static double SpectrumValue(SignalSpectrumPoint point, int curve) => curve switch
    { 0 => point.FftPeakAmplitude, 1 => point.PowerSpectrum, 2 => point.PowerDensity, _ => throw new ArgumentOutOfRangeException(nameof(curve)) };

    // Grid peaks, not modal estimates. No interpolation or added frequency precision.
    public static IReadOnlyList<SignalPeak> FindPeaks(IReadOnlyList<SignalSpectrumPoint> spectrum, int curve, double lower, double upper)
    {
        if (spectrum.Count < 3 || !double.IsFinite(lower) || !double.IsFinite(upper) || lower < 0 || upper <= lower || upper > spectrum[^1].FrequencyHz || curve is < 0 or > 2)
            throw new ArgumentException("峰值搜索频段须在 0 至奈奎斯特频率内，且终点大于起点。");
        double largest = 0;
        foreach (var p in spectrum)
            if (p.FrequencyHz >= lower && p.FrequencyHz <= upper) largest = Math.Max(largest, SpectrumValue(p, curve));
        if (largest <= 0) return [];
        var peaks = new List<SignalPeak>();
        for (var i = 1; i < spectrum.Count - 1; i++)
        {
            var value = SpectrumValue(spectrum[i], curve);
            if (value <= 0 || value < largest * .01 || value <= SpectrumValue(spectrum[i - 1], curve)) continue;
            var end = i;
            while (end + 1 < spectrum.Count && SpectrumValue(spectrum[end + 1], curve) == value) end++;
            if (end < spectrum.Count - 1 && value > SpectrumValue(spectrum[end + 1], curve))
            {
                var bin = i + (end - i) / 2; var p = spectrum[bin];
                if (p.FrequencyHz >= lower && p.FrequencyHz <= upper) peaks.Add(new(bin, p.FrequencyHz, value));
            }
            i = end;
        }
        return peaks.OrderByDescending(p => p.Value).ThenBy(p => p.FrequencyHz).Take(10).ToArray();
    }

    public static SignalFrequencyReading FrequencyAt(SignalAnalysisResult result, int curve, double frequency)
    {
        if (!double.IsFinite(frequency) || frequency < 0 || frequency > result.Header.ActualRateHz / 2)
            throw new ArgumentException("频率须在 0 至奈奎斯特频率内。");
        var bin = (int)Math.Clamp(Math.Round(frequency * result.Options.SegmentLength / result.Header.ActualRateHz, MidpointRounding.AwayFromZero), 0, result.Spectrum.Count - 1);
        var point = result.Spectrum[bin]; return new(bin, point.FrequencyHz, SpectrumValue(point, curve));
    }
}
