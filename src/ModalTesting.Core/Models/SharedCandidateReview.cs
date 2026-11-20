using System.Numerics;

namespace ModalTesting.Core.Models;

public sealed record SharedCandidateReviewOptions(
    [property: System.Text.Json.Serialization.JsonRequired] string Algorithm = SharedCandidateReview.Algorithm,
    [property: System.Text.Json.Serialization.JsonRequired] bool NoiseAssumptionsConfirmed = false)
{
    public void Validate()
    {
        if (Algorithm != SharedCandidateReview.Algorithm) throw new ArgumentException("未知的候选复核算法。");
    }
}
public enum SharedCandidateStatus { NotRecommended, NeedsReview, Recommended }
public sealed record SharedCandidateChannelEvidence(Guid MeasurementId, string Name, bool AmplitudeSupported,
    double OrderRelativeError, double LocalRelativeError, double? ModalToNoiseRatio, double? ResidualToNoiseRatio,
    bool NoiseSupported, string NoiseUnavailable, double? NoiseFloor, int ClampedPoints, double? EffectiveAverages, string Reason);
public sealed record SharedCandidateNoiseProfile(IReadOnlyList<double?>? Values, string Reason, double? Floor, int ClampedPoints, double? EffectiveAverages);
public sealed record SharedCandidateEvidence(string PoleKey, SharedCandidateStatus Status, int StructuralConsecutive,
    int RecommendationConsecutive, bool OverallQualityPassed, bool Resolved, bool BandCovered, double MinimumHz, double MaximumHz,
    int FrequencyRows, IReadOnlyList<SharedCandidateChannelEvidence> Channels, string Reason);

/// <summary>Separate structural repeatability, overall fit quality and conditional local output-noise evidence.</summary>
public sealed class SharedCandidateReview
{
    public const string Algorithm = "shared-candidate-local-noise-review-v1";
    public const double MinimumModalToNoise = 5;
    public const double MaximumResidualToNoise = 2.5;
    public const double HalfWidthMultiplier = 3;
    public const int MinimumFrequencyRows = 9;
    public const double MinimumBandwidthBins = 2;
    public SharedCandidateReview(SharedModalConsistency consistency, SharedCandidateReviewOptions options)
    {
        options.Validate(); Options = options;
        var input = consistency.Input; var scan = consistency.Scan;
        var frequency = scan.Band.Select(s => s.FrequencyHz).ToArray();
        var spacing = frequency.Zip(frequency.Skip(1), (a, b) => b - a).Max();
        var noise = CreateNoiseProfiles(input);
        NoiseProfiles = noise;
        var legacy = consistency.Evidence.ToDictionary(e => e.PoleKey);
        var reviewed = new Dictionary<string, SharedCandidateEvidence>();
        foreach (var order in scan.Orders)
        {
            var estimate = consistency.Estimates.Single(e => e.Order == order.Order);
            if (estimate.Failure is not null)
            {
                foreach (var p in order.Poles) reviewed.Add(p.Key, new(p.Key, SharedCandidateStatus.NotRecommended, 0, 0, false, false, false,
                    p.FrequencyHz, p.FrequencyHz, 0, [], "本阶重构不可用：" + estimate.Failure));
                continue;
            }
            var fits = estimate.Channels.Select((c, i) => new AdvancedModalResult(input.Channels[i].Response, input.Options, scan.Orders, c.Residues, c.UpperResidual, c.LowerResidual)).ToArray();
            foreach (var pole in order.Poles)
            {
                var e = legacy[pole.Key]; var halfWidth = Math.Max(HalfWidthMultiplier * pole.FrequencyHz * pole.DampingRatio, MinimumFrequencyRows * spacing / 2);
                var indices = Enumerable.Range(0, frequency.Length).Where(k => Math.Abs(frequency[k] - pole.FrequencyHz) <= halfWidth + spacing * 1e-9).ToArray();
                var covered = pole.FrequencyHz - frequency[0] >= halfWidth && frequency[^1] - pole.FrequencyHz >= halfWidth;
                var resolved = 2 * pole.FrequencyHz * pole.DampingRatio >= MinimumBandwidthBins * spacing && indices.Length >= MinimumFrequencyRows;
                var amplitudes = fits.Select(c =>
                {
                    var r = c.Selected.Single(r => r.PoleKey == pole.Key);
                    return new Complex(r.Real, r.Imaginary).Magnitude / c.Band.Max(s => s.Magnitude) / (2 * Math.PI * pole.FrequencyHz * pole.DampingRatio);
                }).ToArray();
                var maxAmplitude = amplitudes.Max();
                var channels = fits.Select((fit, c) =>
                {
                    var residue = estimate.Channels[c].Residues.Single(r => r.PoleKey == pole.Key); var r = new Complex(residue.Real, residue.Imaginary);
                    var supported = amplitudes[c] >= SharedModalConsistency.MinimumPeakFraction && amplitudes[c] >= maxAmplitude * SharedModalConsistency.SupportFraction;
                    var scale = fit.Band.Max(s => s.Magnitude);
                    var localError = Math.Sqrt(indices.Sum(k => Square(fit.ResidualSamples[k].Value / scale)) /
                        Math.Max(indices.Sum(k => Square(fit.Band[k].Value / scale)), 1e-300));
                    var unavailable = noise[c].Reason;
                    double? modeRatio = null, residualRatio = null;
                    if (unavailable.Length == 0 && indices.Length > 0)
                    {
                        if (indices.Any(k => noise[c].Values![k] is null)) unavailable = "局部频段存在不可估计方差的频点";
                        else
                        {
                            var mode = 0d; var residual = 0d;
                            foreach (var k in indices)
                            {
                                var s = new Complex(0, 2 * Math.PI * frequency[k]);
                                var component = r / (s - pole.Pole) + Complex.Conjugate(r) / (s - Complex.Conjugate(pole.Pole));
                                var std = noise[c].Values![k]!.Value;
                                mode += Square(component / std); residual += Square(fit.ResidualSamples[k].Value / std);
                            }
                            modeRatio = Math.Sqrt(mode / indices.Length); residualRatio = Math.Sqrt(residual / indices.Length);
                            if (!double.IsFinite(modeRatio.Value) || !double.IsFinite(residualRatio.Value)) { modeRatio = residualRatio = null; unavailable = "局部噪声比超出数值范围"; }
                        }
                    }
                    var noisePass = supported && modeRatio >= MinimumModalToNoise && residualRatio <= MaximumResidualToNoise;
                    var reasons = new List<string>();
                    if (!supported) reasons.Add("模态分量幅值支持不足");
                    if (fit.RelativeError > consistency.Options.MaximumRelativeError) reasons.Add("整段误差超限");
                    if (unavailable.Length > 0) reasons.Add(unavailable);
                    else
                    {
                        if (modeRatio < MinimumModalToNoise) reasons.Add("模态分量/噪声不足");
                        if (residualRatio > MaximumResidualToNoise) reasons.Add("局部残差高于噪声容限");
                    }
                    return new SharedCandidateChannelEvidence(input.Channels[c].Definition.Id, input.Channels[c].Definition.Name, supported,
                        fit.RelativeError!.Value, localError, modeRatio, residualRatio, noisePass, unavailable, noise[c].Floor, noise[c].ClampedPoints, noise[c].EffectiveAverages,
                        reasons.Count == 0 ? "本响应的局部噪声证据满足门槛" : string.Join("；", reasons));
                }).ToArray();
                var priorKey = pole.PreviousIndex is { } priorIndex ? $"{pole.Order - 2}:{priorIndex}" : "";
                reviewed.TryGetValue(priorKey, out var previous);
                var structuralPassed = previous is not null && pole.Stability == PoleStability.FrequencyAndDamping && e.Mac >= consistency.Options.MinimumMac &&
                    channels.Count(c => c.AmplitudeSupported) >= 2 && previous.Channels.Count(c => c.AmplitudeSupported) >= 2;
                var structural = structuralPassed ? previous!.StructuralConsecutive + 1 : 0;
                var overall = e.MaximumRelativeError <= consistency.Options.MaximumRelativeError;
                var commonSupport = previous is null ? 0 : channels.Count(c => c.NoiseSupported && previous.Channels.Any(p => p.MeasurementId == c.MeasurementId && p.NoiseSupported));
                var qualityPassed = previous is not null && (options.NoiseAssumptionsConfirmed ? commonSupport >= 2 : overall && previous.OverallQualityPassed);
                var passed = structuralPassed && qualityPassed && resolved && covered && previous!.Resolved && previous.BandCovered;
                var consecutive = passed ? previous!.RecommendationConsecutive + 1 : 0;
                var status = consecutive >= input.Options.StableTransitions ? SharedCandidateStatus.Recommended :
                    structural > 0 || pole.Consecutive >= input.Options.StableTransitions ? SharedCandidateStatus.NeedsReview : SharedCandidateStatus.NotRecommended;
                if (!resolved || channels.Count(c => c.AmplitudeSupported) < 2 ||
                    options.NoiseAssumptionsConfirmed && channels.Count(c => c.NoiseUnavailable.Length == 0) >= 2 && channels.Count(c => c.AmplitudeSupported && c.ModalToNoiseRatio >= MinimumModalToNoise) < 2)
                    status = SharedCandidateStatus.NotRecommended;
                var reasons = new List<string>();
                if (!structuralPassed) reasons.Add("频率/阻尼/响应分布尚未同时稳定，或相邻阶次响应不足");
                if (!overall) reasons.Add("整体质量：存在整段误差超限响应，见逐响应表");
                if (!covered) reasons.Add("候选局部频段两侧覆盖不足");
                if (!resolved) reasons.Add("共振带宽或局部频点不足，不能排除窄带干扰/分辨率不足");
                if (options.NoiseAssumptionsConfirmed && commonSupport < 2) reasons.Add("噪声复核：相邻两阶共同通过的响应少于 2");
                if (!options.NoiseAssumptionsConfirmed) reasons.Add("未启用条件化噪声推荐，仍要求相邻两阶整段误差通过");
                if (consecutive < input.Options.StableTransitions) reasons.Add($"推荐连续 {consecutive}/{input.Options.StableTransitions} 次");
                else reasons.Add(options.NoiseAssumptionsConfirmed ? "局部噪声与稳定性证据满足推荐条件；整体质量提示保留" : "稳定性、覆盖与整体质量满足推荐条件");
                reviewed.Add(pole.Key, new(pole.Key, status, structural, consecutive, overall, resolved, covered,
                    indices.Length == 0 ? pole.FrequencyHz : frequency[indices[0]], indices.Length == 0 ? pole.FrequencyHz : frequency[indices[^1]], indices.Length,
                    Array.AsReadOnly(channels), string.Join("；", reasons)));
            }
        }
        Evidence = Array.AsReadOnly(scan.Poles.Select(p => reviewed[p.Key]).ToArray());
    }
    // Shared by candidate and post-refinement review; keep the v1 per-response floor definition identical.
    public static IReadOnlyList<SharedCandidateNoiseProfile> CreateNoiseProfiles(AdvancedSharedModalInput input) => CreateNoiseProfiles(new ModalRefinementInput(input));
    public static IReadOnlyList<SharedCandidateNoiseProfile> CreateNoiseProfiles(ModalRefinementInput input)
    {
        var frequency = input.Channels[0].Samples.Select(s => s.FrequencyHz).ToArray();
        return Array.AsReadOnly(input.Channels.Select((_, i) => NoiseStandardDeviation(i)).ToArray());
        SharedCandidateNoiseProfile NoiseStandardDeviation(int channel)
        {
            var transfer = input.Transfers[channel];
            if (transfer is null) return new(null, "缺少 H1 自谱/互谱及平均来源", null, 0, null);
            var quality = transfer.Spectrum.Quality;
            if (quality.UnavailableReason.Length > 0) return new(null, quality.UnavailableReason, null, 0, quality.EffectiveAverages);
            var variances = transfer.Spectrum.Bins.Select((b, k) => (b.FrequencyHz, V: quality.Variances[k])).ToDictionary(b => b.FrequencyHz, b => b.V);
            var values = frequency.Select(f => variances.GetValueOrDefault(f) is { } v ? Math.Sqrt(v) / Math.Pow(2 * Math.PI * f, 2) : (double?)null).ToArray();
            var scale = input.Channels[channel].Samples.Max(s => s.Magnitude);
            var maximum = values.Where(v => v is not null && double.IsFinite(v.Value)).DefaultIfEmpty(0).Max() ?? 0;
            if (maximum <= scale * 1e-14) return new(null, "方差接近全零或缺失，无法形成噪声依据", null, 0, quality.EffectiveAverages);
            var floor = Math.Max(maximum * .001, scale * 1e-6);
            return new(Array.AsReadOnly(values.Select(v => v is { } x && double.IsFinite(x) ? Math.Max(x, floor) : (double?)null).ToArray()), "", floor,
                values.Count(v => v is { } x && x < floor), quality.EffectiveAverages);
        }
    }
    private static double Square(Complex value) => value.Real * value.Real + value.Imaginary * value.Imaginary;
    public SharedCandidateReviewOptions Options { get; }
    public IReadOnlyList<SharedCandidateNoiseProfile> NoiseProfiles { get; }
    public IReadOnlyList<SharedCandidateEvidence> Evidence { get; }
}
