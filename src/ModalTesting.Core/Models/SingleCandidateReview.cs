using System.Numerics;
using System.Text.Json.Serialization;
using ModalTesting.Core.Signals;

namespace ModalTesting.Core.Models;

public sealed record SingleCandidateReviewOptions(
    [property: JsonRequired] string Algorithm = SingleCandidateReview.Algorithm,
    [property: JsonRequired] bool NoiseAssumptionsConfirmed = false)
{
    public void Validate()
    {
        if (Algorithm != SingleCandidateReview.Algorithm) throw new ArgumentException("未知的单响应候选复核算法。");
    }
}
public sealed record SingleOrderEstimate(int Order, string? Failure, IReadOnlyList<ModalResidue> Residues, double UpperResidual, double LowerResidual);
public sealed record SingleCandidateReviewData(SingleCandidateReviewOptions Options, string? NoiseSourceFingerprint, IReadOnlyList<SingleOrderEstimate> Estimates);
public sealed record SingleCandidateEvidence(string PoleKey, SharedCandidateStatus Status, int RecommendationConsecutive,
    bool OverallQualityPassed, bool Resolved, bool BandCovered, double MinimumHz, double MaximumHz, int FrequencyRows,
    SharedCandidateChannelEvidence? Response, string Reason);

/// <summary>Saved per-order LSFD estimates; derived SISO review never fits on load and never invents response MAC.</summary>
public sealed class SingleCandidateReview
{
    public const string Algorithm = "single-candidate-local-noise-review-v1";
    public const double MaximumRelativeError = .05;
    public const double MinimumPeakFraction = 1e-4;
    public SingleCandidateReview(AdvancedModalResult scan, SignalTransferInput? transfer, SingleCandidateReviewData data)
    {
        ArgumentNullException.ThrowIfNull(data.Options); data.Options.Validate();
        var input = new ModalRefinementInput(scan, transfer);
        if (data.NoiseSourceFingerprint != transfer?.Spectrum.Fingerprint) throw new ArgumentException("单响应候选复核的 H1 来源指纹不一致。");
        if (data.Estimates is null || data.Estimates.Count != scan.Orders.Count) throw new ArgumentException("单响应逐阶估计不完整。");
        var frequency = scan.Band.Select(s => s.FrequencyHz).ToArray();
        var spacing = frequency.Zip(frequency.Skip(1), (a,b) => b-a).Max();
        var noise = SharedCandidateReview.CreateNoiseProfiles(input)[0]; Noise = noise;
        var evidence = new Dictionary<string, SingleCandidateEvidence>(); var estimates = new List<SingleOrderEstimate>();
        for (var n = 0; n < scan.Orders.Count; n++)
        {
            var order = scan.Orders[n]; var row = data.Estimates[n];
            if (row is null || row.Order != order.Order || row.Residues is null || row.Failure?.Length > 500 ||
                !double.IsFinite(row.UpperResidual) || !double.IsFinite(row.LowerResidual)) throw new ArgumentException("单响应逐阶估计无效。");
            if (row.Failure is { } failure)
            {
                if (row.Residues.Count != 0 || row.UpperResidual != 0 || row.LowerResidual != 0) throw new ArgumentException("失败阶次不能携带重构参数。");
                estimates.Add(new(row.Order, failure, [], 0, 0));
                foreach (var p in order.Poles) evidence.Add(p.Key, new(p.Key, SharedCandidateStatus.NotRecommended, 0, false, false, false,
                    p.FrequencyHz, p.FrequencyHz, 0, null, "本阶重构不可用：" + failure));
                continue;
            }
            if (order.Failure is not null || order.Poles.Count == 0 || row.Residues.Any(r => r is null) ||
                !row.Residues.Select(r => r.PoleKey).SequenceEqual(order.Poles.Select(p => p.Key))) throw new ArgumentException("逐阶留数必须覆盖本阶全部极点并保持顺序。");
            var fit = new AdvancedModalResult(scan.Input, scan.Options, scan.Orders, row.Residues, row.UpperResidual, row.LowerResidual);
            estimates.Add(row with { Residues = Array.AsReadOnly(row.Residues.ToArray()) });
            var scale = scan.Band.Max(s => s.Magnitude);
            foreach (var pole in order.Poles)
            {
                var halfWidth = Math.Max(SharedCandidateReview.HalfWidthMultiplier * pole.FrequencyHz * pole.DampingRatio, SharedCandidateReview.MinimumFrequencyRows * spacing / 2);
                var indices = Enumerable.Range(0, frequency.Length).Where(k => Math.Abs(frequency[k] - pole.FrequencyHz) <= halfWidth + spacing * 1e-9).ToArray();
                var covered = pole.FrequencyHz - frequency[0] >= halfWidth && frequency[^1] - pole.FrequencyHz >= halfWidth;
                var resolved = 2 * pole.FrequencyHz * pole.DampingRatio >= SharedCandidateReview.MinimumBandwidthBins * spacing && indices.Length >= SharedCandidateReview.MinimumFrequencyRows;
                var residue = row.Residues.Single(r => r.PoleKey == pole.Key); var r = new Complex(residue.Real, residue.Imaginary);
                var amplitude = r.Magnitude / scale / (2 * Math.PI * pole.FrequencyHz * pole.DampingRatio);
                var supported = double.IsFinite(amplitude) && amplitude >= MinimumPeakFraction;
                var localError = Math.Sqrt(indices.Sum(k => Square(fit.ResidualSamples[k].Value / scale)) / Math.Max(indices.Sum(k => Square(scan.Band[k].Value / scale)), 1e-300));
                var unavailable = noise.Reason; double? modeRatio = null, residualRatio = null;
                if (unavailable.Length == 0)
                {
                    if (indices.Length == 0 || indices.Any(k => noise.Values![k] is null)) unavailable = "局部频段存在不可估计方差的频点";
                    else
                    {
                        var mode = 0d; var residual = 0d;
                        foreach (var k in indices)
                        {
                            var s = new Complex(0, 2 * Math.PI * frequency[k]);
                            var component = r / (s - pole.Pole) + Complex.Conjugate(r) / (s - Complex.Conjugate(pole.Pole));
                            var std = noise.Values![k]!.Value;
                            mode += Square(component / std); residual += Square(fit.ResidualSamples[k].Value / std);
                        }
                        modeRatio = Math.Sqrt(mode / indices.Length); residualRatio = Math.Sqrt(residual / indices.Length);
                        if (!double.IsFinite(modeRatio.Value) || !double.IsFinite(residualRatio.Value)) { modeRatio = residualRatio = null; unavailable = "局部噪声比超出数值范围"; }
                    }
                }
                var overall = fit.RelativeError <= MaximumRelativeError;
                var noisePass = supported && modeRatio >= SharedCandidateReview.MinimumModalToNoise && residualRatio <= SharedCandidateReview.MaximumResidualToNoise;
                evidence.TryGetValue(pole.PreviousIndex is { } prior ? $"{pole.Order-2}:{prior}" : "", out var previous);
                var structural = pole.Stability == PoleStability.FrequencyAndDamping && supported && previous?.Response?.AmplitudeSupported == true;
                var quality = previous is not null && (data.Options.NoiseAssumptionsConfirmed ? noisePass && previous.Response?.NoiseSupported == true : overall && previous.OverallQualityPassed);
                var passed = structural && quality && resolved && covered && previous!.Resolved && previous.BandCovered;
                var consecutive = passed ? previous!.RecommendationConsecutive + 1 : 0;
                var status = consecutive >= scan.Options.StableTransitions ? SharedCandidateStatus.Recommended :
                    pole.Consecutive >= scan.Options.StableTransitions || structural ? SharedCandidateStatus.NeedsReview : SharedCandidateStatus.NotRecommended;
                if (!resolved || !supported || data.Options.NoiseAssumptionsConfirmed && unavailable.Length == 0 && modeRatio < SharedCandidateReview.MinimumModalToNoise)
                    status = SharedCandidateStatus.NotRecommended;
                var reasons = new List<string>();
                if (!structural) reasons.Add("频率/阻尼尚未同时稳定，或相邻阶次幅值支持不足");
                if (!overall) reasons.Add("本阶整段重构误差超过 5%");
                if (!covered) reasons.Add("候选局部频段两侧覆盖不足");
                if (!resolved) reasons.Add("共振带宽或局部频点不足，需排查窄带干扰及分辨率");
                if (!supported) reasons.Add("模态分量幅值支持不足");
                if (unavailable.Length > 0) reasons.Add(unavailable);
                else
                {
                    if (modeRatio < SharedCandidateReview.MinimumModalToNoise) reasons.Add("模态分量/噪声不足");
                    if (residualRatio > SharedCandidateReview.MaximumResidualToNoise) reasons.Add("局部残差高于噪声容限");
                }
                if (data.Options.NoiseAssumptionsConfirmed && !quality) reasons.Add("相邻两阶未同时取得局部噪声支持");
                if (!data.Options.NoiseAssumptionsConfirmed) reasons.Add("整段重构误差判据：要求相邻两阶整段误差通过，噪声比仅供查看");
                if (consecutive < scan.Options.StableTransitions) reasons.Add($"推荐连续 {consecutive}/{scan.Options.StableTransitions} 次");
                else reasons.Add(data.Options.NoiseAssumptionsConfirmed ? "满足 H1 局部噪声判据，整段质量提示保留" : "满足稳定、覆盖和整段质量推荐条件");
                var reason = string.Join("；", reasons);
                var response = new SharedCandidateChannelEvidence(Guid.Empty, "当前响应", supported, fit.RelativeError!.Value, localError, modeRatio, residualRatio,
                    noisePass, unavailable, noise.Floor, noise.ClampedPoints, noise.EffectiveAverages, reason);
                evidence.Add(pole.Key, new(pole.Key, status, consecutive, overall, resolved, covered,
                    indices.Length == 0 ? pole.FrequencyHz : frequency[indices[0]], indices.Length == 0 ? pole.FrequencyHz : frequency[indices[^1]], indices.Length, response, reason));
            }
        }
        Data = data with { Estimates = estimates.AsReadOnly() }; Transfer = transfer;
        Evidence = Array.AsReadOnly(scan.Poles.Select(p => evidence[p.Key]).ToArray());
    }
    private static double Square(Complex v) => v.Real*v.Real + v.Imaginary*v.Imaginary;
    public SingleCandidateReviewData Data { get; }
    public SignalTransferInput? Transfer { get; }
    public SharedCandidateNoiseProfile Noise { get; }
    public IReadOnlyList<SingleCandidateEvidence> Evidence { get; }
}
