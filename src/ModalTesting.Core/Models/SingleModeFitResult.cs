using System.Numerics;

namespace ModalTesting.Core.Models;

/// <summary>A local real-mode receptance fit, distinct from imported CMP reference parameters.</summary>
public sealed class SingleModeFitResult
{
    public SingleModeFitResult(FrequencyResponse input, double minimumHz, double maximumHz, double frequencyHz,
        double dampingRatio, double compliance, Complex background, double relativeError, double variationError,
        IEnumerable<FrfSample> fittedSamples, IEnumerable<string> warnings, LocalModalSearchSettings? searchSettings = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(fittedSamples);
        ArgumentNullException.ThrowIfNull(warnings);
        if (!double.IsFinite(frequencyHz) || frequencyHz <= 0 || !double.IsFinite(dampingRatio) || dampingRatio <= 0 || dampingRatio >= 1 ||
            !double.IsFinite(compliance) || compliance == 0 || !double.IsFinite(background.Magnitude) ||
            !double.IsFinite(relativeError) || relativeError < 0 || !double.IsFinite(variationError) || variationError < 0 ||
            !double.IsFinite(minimumHz) || !double.IsFinite(maximumHz) || minimumHz >= maximumHz)
            throw new ArgumentException("拟合结果包含无效数值。");
        var samples = fittedSamples.ToArray();
        if (samples.Length < 2 || samples.Any(s => !double.IsFinite(s.Magnitude)))
            throw new ArgumentException("拟合曲线无效。", nameof(fittedSamples));
        var measured = input.Samples.Where(s => s.FrequencyHz >= minimumHz && s.FrequencyHz <= maximumHz).ToArray();
        if (searchSettings is not null)
        {
            if (measured.Length < 2) throw new ArgumentException("拟合频段缺少频点。");
            searchSettings.Validate(measured[0].FrequencyHz, measured[^1].FrequencyHz);
            var b = searchSettings.Bounds[0];
            if (frequencyHz <= b.MinimumFrequencyHz || frequencyHz >= b.MaximumFrequencyHz || dampingRatio <= b.MinimumDampingRatio || dampingRatio >= b.MaximumDampingRatio)
                throw new ArgumentException("单模态参数超出本次搜索范围。");
        }
        if (samples.Length != measured.Length || samples.Where((s, i) => s.FrequencyHz != measured[i].FrequencyHz).Any())
            throw new ArgumentException("拟合曲线必须对应输入频段的实际频率点。", nameof(fittedSamples));
        var residuals = measured.Select((s, i) => new FrfSample(s.FrequencyHz, s.Value - samples[i].Value)).ToArray();
        if (residuals.Any(s => !double.IsFinite(s.Magnitude))) throw new ArgumentException("残差超出数值范围。");
        Input = input;
        MinimumFrequencyHz = minimumHz;
        MaximumFrequencyHz = maximumHz;
        FrequencyHz = frequencyHz;
        DampingRatio = dampingRatio;
        StaticCompliance = compliance;
        Background = background;
        RelativeError = relativeError;
        VariationError = variationError;
        Samples = Array.AsReadOnly(samples);
        ResidualSamples = Array.AsReadOnly(residuals);
        Warnings = Array.AsReadOnly(warnings.ToArray());
        SearchSettings = searchSettings?.Snapshot();
    }

    public const string Algorithm = "isolated-receptance-v1";
    public LocalModalSearchSettings? SearchSettings { get; }
    public FrequencyResponse Input { get; }
    public double MinimumFrequencyHz { get; }
    public double MaximumFrequencyHz { get; }
    public double FrequencyHz { get; }
    public double DampingRatio { get; }
    public double DampingPercent => 100 * DampingRatio;
    /// <summary>Signed modal static compliance B in m/N; not a measured structural mass.</summary>
    public double StaticCompliance { get; }
    public Complex Background { get; }
    public double RelativeError { get; }
    public double RelativeErrorPercent => 100 * RelativeError;
    public double VariationError { get; }
    public IReadOnlyList<FrfSample> Samples { get; }
    public IReadOnlyList<FrfSample> ResidualSamples { get; }
    public IReadOnlyList<string> Warnings { get; }
    public bool NeedsReview => Warnings.Count > 0;
}
