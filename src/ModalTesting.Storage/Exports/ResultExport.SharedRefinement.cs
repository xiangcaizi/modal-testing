using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Storage.Exports;
public sealed partial class ResultExport
{
    private static ResultExport PrepareSharedRefinement(AdvancedSharedModalResult baseline, ResultExportRequest request)
    {
        var r = baseline.Refinement ?? throw new ArgumentException("尚无参数精修结果。");
        string[] common = ["group_fingerprint", "algorithm", "weighting", "assumptions_confirmed", "iterations", "stop", "before_weighted_error", "after_weighted_error", "measurement_id", "measurement_name", "before_channel_error", "after_channel_error", "std_floor_m_per_n", "clamped_points", "weight_evidence"];
        object?[] Metadata(int i) => [baseline.Input.Fingerprint, SharedModalRefinement.Algorithm, r.Data.Weighting.ToString(), r.Data.AssumptionsConfirmed, r.Data.Iterations, r.Data.Stop.ToString(),
            r.BeforeWeightedError, r.AfterWeightedError, baseline.Input.Channels[i].Definition.Id.ToString(), baseline.Input.Channels[i].Definition.Name,
            baseline.Channels[i].RelativeError, r.RelativeErrors[i], r.Weights.Floor, r.Weights.ClampedPoints, r.Weights.Evidence];
        if (request.Content == ExportContent.RefinementParameters)
        {
            string[] extra = ["original_pole_key", "before_frequency_hz", "after_frequency_hz", "before_damping_ratio", "after_damping_ratio", "residue_real", "residue_imaginary", "upper_residual", "lower_residual"];
            return new(request, [..common, ..extra, ..RefinementReviewHeaders], () => r.Data.Channels.SelectMany((c, i) => r.Data.Poles.Select((p, j) => (object?[])[..Metadata(i), p.OriginalKey,
                baseline.Scan.SelectedPoles[j].FrequencyHz, p.FrequencyHz, baseline.Scan.SelectedPoles[j].DampingRatio, p.DampingRatio,
                c.Residues[j].Real, c.Residues[j].Imaginary, c.UpperResidual, c.LowerResidual, ..RefinementReviewValues(r,j,i)])), null, FrfUnit.MetresPerNewton, "共享极点 · 精修参数及同批数据质量复核（不继承扫描稳定结论）");
        }
        string[] columns = ["frequency_hz", "input_real", "input_imaginary", "before_real", "before_imaginary", "after_real", "after_imaginary", "after_residual_real", "after_residual_imaginary", "row_multiplier"];
        return new(request, [..common, ..columns], () => baseline.Channels.SelectMany((c, i) => c.Band.Select((s, k) =>
        {
            var refined = r.Samples[i][k].Value; var residual = s.Value - refined; var before = c.Samples[k].Value;
            return (object?[])[..Metadata(i), s.FrequencyHz, s.Value.Real, s.Value.Imaginary, before.Real, before.Imaginary, refined.Real, refined.Imaginary, residual.Real, residual.Imaginary, r.Weights.Multipliers[i][k]];
        })), null, FrfUnit.MetresPerNewton, "共享极点 · 精修曲线与权重");
    }
    private static readonly string[] RefinementReviewHeaders=["review_algorithm","review_scope","review_status","review_frequency_change_percent","review_damping_change_points","review_minimum_hz","review_maximum_hz","review_rows","review_covered","review_before_resolved","review_after_resolved","review_before_local_error","review_after_local_error","review_before_residual_to_noise","review_after_residual_to_noise","review_before_modal_to_noise","review_after_modal_to_noise","review_residual_increased","review_noise_unavailable","review_reason","review_channel_reason","review_noise_floor","review_clamped_points","review_effective_averages","review_maximum_order_error","review_maximum_residual_to_noise","review_minimum_modal_to_noise"];
    private static object?[] RefinementReviewValues(SharedModalRefinement r,int pole,int channel)
    {
        var p=r.Review.Poles[pole];var c=p.Channels[channel];var n=r.Review.NoiseProfiles[channel];
        return [SharedRefinementReview.Algorithm,"same-data-not-independent-validation",p.Status.ToString(),p.FrequencyChangePercent,p.DampingChangePoints,p.MinimumHz,p.MaximumHz,p.Rows,p.Covered,p.BeforeResolved,p.AfterResolved,c.BeforeLocalError,c.AfterLocalError,c.BeforeResidualToNoise,c.AfterResidualToNoise,c.BeforeModalToNoise,c.AfterModalToNoise,c.ResidualIncreased,c.NoiseUnavailable,p.Reason,c.Reason,n.Floor,n.ClampedPoints,n.EffectiveAverages,SharedRefinementReview.MaximumRelativeError,SharedCandidateReview.MaximumResidualToNoise,SharedCandidateReview.MinimumModalToNoise];
    }
}
