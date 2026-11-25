using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Storage.Exports;
public sealed partial class ResultExport
{
    private static readonly string[] SingleAdoptionHeaders = ["refinement_available", "refinement_adopted", "default_result_origin", "refinement_adoption_eligible", "refinement_adoption_reason", "identification_algorithm"];
    private static object?[] SingleAdoptionValues(AdvancedModalResult r) => [r.Refinement is not null, r.RefinementAdopted,
        r.CurrentResult == SingleModalResultKind.RealModal ? "real-modal" : r.CurrentResult == SingleModalResultKind.ComplexRefinement ? "adopted-refinement" : r.Selected.Count == 0 ? "scan-only" : "original-reconstruction", r.CanAdoptRefinement, r.RefinementAdoptionReason, r.AlgorithmId];
    private static ResultExport PrepareSingleRefinement(AdvancedModalResult baseline, MeasurementDefinition definition, ResultExportRequest request)
    {
        if (request.Format != ExportFormat.Csv || request.MinimumHz is not null || request.MaximumHz is not null || request.Unit is not null && request.Unit != FrfUnit.MetresPerNewton)
            throw new ArgumentException("单响应精修导出使用 CSV、SI 单位和保存的扫描频段。");
        var r = baseline.Refinement ?? throw new ArgumentException("尚无单响应精修结果。");
        string[] common = ["schema", "algorithm", "input_source", "input_fingerprint", "noise_source_fingerprint", "measurement_id", "measurement_name", "minimum_hz", "maximum_hz", "weighting", "assumptions_confirmed", "iterations", "stop", "before_weighted_error", "after_weighted_error", "before_relative_error", "after_relative_error", "std_floor_m_per_n", "clamped_points", "weight_evidence"];
        object?[] metadata = [Schema, r.Data.Algorithm, baseline.Input.Source, baseline.SourceFingerprint, r.Data.NoiseSourceFingerprint, definition.Id.ToString(), definition.Name, baseline.Options.MinimumHz, baseline.Options.MaximumHz,
            r.Data.Weighting.ToString(), r.Data.AssumptionsConfirmed, r.Data.Iterations, r.Data.Stop.ToString(), r.BeforeWeightedError, r.AfterWeightedError, baseline.RelativeError, r.RelativeErrors[0], r.Weights.Floor, r.Weights.ClampedPoints, r.Weights.Evidence];
        var c = r.Data.Channels[0];
        common = [..common, ..SingleAdoptionHeaders]; metadata = [..metadata, ..SingleAdoptionValues(baseline)];
        if (request.Content == ExportContent.RefinementParameters)
        {
            string[] extra = ["original_pole_key", "before_frequency_hz", "after_frequency_hz", "before_damping_ratio", "after_damping_ratio", "residue_real", "residue_imaginary", "upper_residual", "lower_residual", "review_required_responses"];
            return new(request, [..common, ..extra, ..RefinementReviewHeaders], () => r.Data.Poles.Select((p, j) => (object?[])[..metadata, p.OriginalKey,
                baseline.SelectedPoles[j].FrequencyHz, p.FrequencyHz, baseline.SelectedPoles[j].DampingRatio, p.DampingRatio, c.Residues[j].Real, c.Residues[j].Imaginary, c.UpperResidual, c.LowerResidual, 1, ..RefinementReviewValues(r, j, 0)]),
                null, FrfUnit.MetresPerNewton, "单响应 · 精修参数与同批数据复核 · " + (baseline.RefinementAdopted ? "已采用" : "未采用，仅供复核") + "（不含多响应一致性结论）");
        }
        string[] columns = ["frequency_hz", "input_real", "input_imaginary", "before_real", "before_imaginary", "after_real", "after_imaginary", "after_residual_real", "after_residual_imaginary", "row_multiplier"];
        return new(request, [..common, ..columns], () => baseline.Band.Select((s, k) =>
        {
            var after = r.Samples[0][k].Value; var residual = s.Value - after; var before = baseline.Samples[k].Value;
            return (object?[])[..metadata, s.FrequencyHz, s.Value.Real, s.Value.Imaginary, before.Real, before.Imaginary, after.Real, after.Imaginary, residual.Real, residual.Imaginary, r.Weights.Multipliers[0][k]];
        }), null, FrfUnit.MetresPerNewton, "单响应 · 精修前后曲线与权重 · " + (baseline.RefinementAdopted ? "已采用" : "未采用，仅供复核"));
    }
}
