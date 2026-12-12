namespace ModalTesting.Core.Signals;

/// <summary>Approximate output-noise H1 uncertainty, not measurement accuracy or a confidence interval.</summary>
public sealed class SignalTransferQuality
{
    private readonly string averagesDescription;
    public const string Algorithm = "h1-output-noise-window-effective-averages-v1";
    public const int MinimumAverages = 4;
    public SignalTransferQuality(SignalTransferSpectrum spectrum)
    {
        var source = spectrum.Source;
        averagesDescription = source.DescribeAverages();
        Segments = source.AverageCount;
        EffectiveAverages = EffectiveCount(source);
        UnavailableReason = source.ReferenceOverloads + source.ResponseOverloads > 0 ? "存在疑似过载" :
            EffectiveAverages < MinimumAverages ? "估计有效平均数少于 4，首版不用于噪声加权" : "";
        // E|Hhat-H|² ≈ (Gyy/Gxx - |H1|²)/Keff. This form also handles a zero cross spectrum.
        Variances = Array.AsReadOnly(spectrum.Bins.Select((b, i) =>
        {
            if (UnavailableReason.Length > 0 || i == 0 || i == spectrum.Bins.Count - 1 || b.H1 is not { } h || b.Coherence is null)
                return (double?)null;
            var variance = Math.Max(0, b.Density.Response / b.Density.Force - h.Magnitude * h.Magnitude) / EffectiveAverages;
            return double.IsFinite(variance) ? variance : (double?)null;
        }).ToArray());
        Assumptions = source.Impacts is null
            ? "近似依据：平稳信号、参考噪声可忽略、输出噪声与输入不相关，且谱泄漏较小。有效平均数仅修正窗重叠，不证明片段独立。"
            : "近似依据：接受的敲击相互独立、结构状态一致、参考噪声可忽略，且响应已充分衰减。接受次数不证明试验独立。";
    }
    public long Segments { get; }
    public double EffectiveAverages { get; }
    public IReadOnlyList<double?> Variances { get; }
    public string UnavailableReason { get; }
    public string Assumptions { get; }
    public string Summary => $"{averagesDescription}；估计有效平均数 {EffectiveAverages:G6}。" +
        (UnavailableReason.Length > 0 ? "\n" + UnavailableReason + "。" : "\n可估计频点噪声方差；这不是频率、阻尼的置信区间。") + "\n" + Assumptions;

    private static double EffectiveCount(SignalTransferSource source)
    {
        var count = source.AverageCount;
        if (source.Impacts is not null || source.Options.OverlapPercent == 0 || count == 1) return count;
        var n = source.Options.SegmentLength;
        var hop = n * (100 - source.Options.OverlapPercent) / 100;
        var window = Enumerable.Range(0, n).Select(i => source.Options.Window == SignalWindow.Hann ? .5 - .5 * Math.Cos(2 * Math.PI * i / n) : 1d).ToArray();
        var energy = window.Sum(w => w * w); var correction = 1d;
        for (var lag = 1; lag < count && lag * hop < n; lag++)
        {
            var shift = lag * hop; var product = 0d;
            for (var i = 0; i < n - shift; i++) product += window[i] * window[i + shift];
            correction += 2 * (1 - (double)lag / count) * Math.Pow(product / energy, 2);
        }
        return count / correction;
    }
}
