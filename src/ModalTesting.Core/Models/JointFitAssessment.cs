namespace ModalTesting.Core.Models;

public enum JointTrialKind { LowerSeeds, HigherSeeds, TrimLow, TrimHigh }
public sealed record JointFitTrial(JointTrialKind Kind, MultiModeFitResult? Fit, string? Failure);
public sealed record JointTrialMetrics(JointTrialKind Kind, double? FrequencyChangePercent,
    double? DampingChangePercent, double? ComplianceChangePercent, double? CommonBandErrorPercent, bool Passed, string Detail)
{
    public bool Completed => FrequencyChangePercent.HasValue;
    public string Outcome => !Completed ? "未完成" : Passed ? "通过" : "需复核";
}

/// <summary>Finite perturbation checks, not order identification or statistical confidence intervals.</summary>
public sealed class JointFitAssessment
{
    public const string Algorithm = "joint-sensitivity-v1";
    public const string CandidateAlgorithm = "magnitude-prominence-v1";
    public JointFitAssessment(MultiModeFitResult baseline, bool automaticSeeds, IEnumerable<JointFitTrial> trials)
    {
        ArgumentNullException.ThrowIfNull(baseline); ArgumentNullException.ThrowIfNull(trials);
        var items = trials.ToArray(); var kinds = Enum.GetValues<JointTrialKind>();
        if (items.Length != kinds.Length) throw new ArgumentException("稳定性检查须包含四次指定扰动。");
        var metrics = new List<JointTrialMetrics>();
        for (var i = 0; i < kinds.Length; i++)
        {
            var t = items[i];
            if (t is null || t.Kind != kinds[i]) throw new ArgumentException("稳定性检查类型或顺序无效。");
            if (t.Fit is null)
            {
                if (string.IsNullOrWhiteSpace(t.Failure) || t.Failure.Length > 1000) throw new ArgumentException("检查失败须保留原因。");
                metrics.Add(new(t.Kind, null, null, null, null, false, t.Failure)); continue;
            }
            var expected = Settings(baseline, t.Kind); var f = t.Fit;
            if (t.Failure is not null || !ReferenceEquals(f.Input, baseline.Input) || f.MinimumFrequencyHz != expected.Low ||
                f.MaximumFrequencyHz != expected.High || !f.InitialFrequencies.SequenceEqual(expected.Seeds))
                throw new ArgumentException("稳定性检查与主结果或指定扰动不一致。");
            var frequency = baseline.Modes.Zip(f.Modes, (a, b) => Math.Abs(b.FrequencyHz / a.FrequencyHz - 1)).Max();
            var damping = baseline.Modes.Zip(f.Modes, (a, b) => Math.Abs(b.DampingRatio / a.DampingRatio - 1)).Max();
            var compliance = baseline.Modes.Zip(f.Modes, (a, b) => Math.Abs(b.StaticCompliance / a.StaticCompliance - 1)).Max();
            // Evaluate every perturbation on the original band, including samples excluded in trimmed fits.
            var input = baseline.Input.Samples.Where(s => s.FrequencyHz >= baseline.MinimumFrequencyHz && s.FrequencyHz <= baseline.MaximumFrequencyHz).ToArray();
            var scale = input.Max(s => s.Magnitude); double numerator = 0, denominator = 0;
            foreach (var s in input)
            {
                var predicted = f.Modes.Aggregate(f.Background, (sum, m) => sum + m.ResponseAt(s.FrequencyHz));
                numerator += Math.Pow(((s.Value - predicted) / scale).Magnitude, 2);
                denominator += Math.Pow(s.Magnitude / scale, 2);
            }
            var error = Math.Sqrt(numerator / denominator);
            if (new[] { frequency, damping, compliance, error }.Any(v => !double.IsFinite(v))) throw new ArgumentException("稳定性检查数值超出范围。");
            var passed = frequency <= .005 && damping <= .1 && compliance <= .1 && error <= Math.Max(baseline.RelativeError * 1.25, baseline.RelativeError + .01);
            metrics.Add(new(t.Kind, 100 * frequency, 100 * damping, 100 * compliance, 100 * error, passed,
                passed ? "参数及同频段重构误差变化在检查阈值内" : "参数或重构误差对扰动敏感"));
        }
        Baseline = baseline; AutomaticSeeds = automaticSeeds; Trials = Array.AsReadOnly(items); Metrics = metrics.AsReadOnly();
    }
    public static (double Low, double High, double[] Seeds) Settings(MultiModeFitResult fit, JointTrialKind kind)
    {
        if (!Enum.IsDefined(kind)) throw new ArgumentException("未知的稳定性检查类型。");
        var low = fit.MinimumFrequencyHz; var high = fit.MaximumFrequencyHz; var seeds = fit.InitialFrequencies.ToArray();
        if (kind is JointTrialKind.LowerSeeds or JointTrialKind.HigherSeeds)
            for (var i = 0; i < seeds.Length; i++)
            {
                var left = i == 0 ? low : fit.InitialFrequencies[i - 1];
                var right = i == seeds.Length - 1 ? high : fit.InitialFrequencies[i + 1];
                seeds[i] += (kind == JointTrialKind.LowerSeeds ? -1 : 1) * .05 * Math.Min(seeds[i] - left, right - seeds[i]);
            }
        else if (kind == JointTrialKind.TrimLow) low += .02 * (high - low);
        else high -= .02 * (high - low);
        return (low, high, seeds);
    }
    public MultiModeFitResult Baseline { get; }
    public bool AutomaticSeeds { get; }
    public IReadOnlyList<JointFitTrial> Trials { get; }
    public IReadOnlyList<JointTrialMetrics> Metrics { get; }
    public bool IsStable => Metrics.All(m => m.Passed);
    public int IncompleteCount => Metrics.Count(m => !m.Completed);
    public string Outcome => IncompleteCount > 0 ? $"{IncompleteCount} 次扰动检查未完成" : IsStable ? "四次扰动检查通过" : "扰动检查需复核";
}
