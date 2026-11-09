using ModalTesting.Core.Signals;

namespace ModalTesting.Numerics.Signals;

public static class SignalBandAnalyzer
{
    // Rectangle integration of the existing one-sided, linear PSD. DC and Nyquist already have their correct weights.
    // Include grid centers inside the requested inclusive band; tolerate only floating-point boundary roundoff.
    public static SignalBandPower Calculate(SignalAnalysisResult result, SignalFrequencyBand band)
    {
        result.Options.Validate(result.Footer.SampleCount); band.Validate(result.Header.ActualRateHz);
        var n = result.Options.SegmentLength; var df = result.Header.ActualRateHz / n;
        if (result.Spectrum.Count != n / 2 + 1) throw new ArgumentException("频谱点数与 FFT 参数不一致。");
        var first = Math.Clamp((int)Math.Ceiling(band.MinimumHz / df - 1e-10), 0, n / 2);
        var last = Math.Clamp((int)Math.Floor(band.MaximumHz / df + 1e-10), 0, n / 2);
        if (last < first) throw new ArgumentException("频段内没有频点，请扩大范围或增加 FFT 点数以提高频率分辨率。");
        double total = 0, totalCorrection = 0, selected = 0, selectedCorrection = 0;
        for (var i = 0; i < result.Spectrum.Count; i++)
        {
            var p = result.Spectrum[i];
            if (!double.IsFinite(p.FrequencyHz) || Math.Abs(p.FrequencyHz - i * df) > df * 1e-9 ||
                !double.IsFinite(p.PowerDensity) || p.PowerDensity < 0)
                throw new ArgumentException("频谱须为等距、有限且非负的线性 PSD。");
            var power = p.PowerDensity * df;
            Add(ref total, ref totalCorrection, power);
            if (i >= first && i <= last) Add(ref selected, ref selectedCorrection, power);
        }
        if (!double.IsFinite(total) || !double.IsFinite(selected)) throw new ArgumentException("频段积分超出有限数值范围。");
        return new(first * df, last * df, df, last - first + 1, selected, Math.Sqrt(selected), total,
            total > 0 ? Math.Clamp(selected / total * 100, 0, 100) : null);
    }

    public static SignalBandComparison Compare(IReadOnlyList<SignalRegionResult> sources, SignalFrequencyBand band)
    {
        SignalRegionComparison.Validate(sources); band.Validate(sources[0].Result.Header.ActualRateHz);
        if (band.ReferenceId is { } id && !sources.Any(r => r.Region.Id == id)) throw new ArgumentException("请从勾选区段中选择参考。");
        var powers = sources.Select(r => Calculate(r.Result, band)).ToArray();
        var reference = band.ReferenceId is { } referenceId ? sources.ToList().FindIndex(r => r.Region.Id == referenceId) : -1;
        var rows = sources.Select((source, i) =>
        {
            double? change = null;
            var status = reference < 0 ? "未选参考" : powers[reference].Rms == 0 ? "参考频段 RMS 为零" : "可比较";
            if (reference >= 0 && powers[reference].Rms > 0)
            {
                var value = (powers[i].Rms / powers[reference].Rms - 1) * 100;
                if (double.IsFinite(value)) change = value; else status = "变化率超出数值范围";
            }
            return new SignalBandRegionResult(source, powers[i], change, status);
        }).ToArray();
        return new(band, Array.AsReadOnly(rows));
    }

    private static void Add(ref double sum, ref double correction, double value)
    {
        var adjusted = value - correction; var next = sum + adjusted;
        correction = (next - sum) - adjusted; sum = next;
    }
}
