using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Storage.Exports;
public sealed partial class ResultExport
{
    private static readonly string[] SingleVersionHeaders = ["schema", "version_a", "version_b", "id_a", "id_b", "input_identity_algorithm", "input_a", "input_b", "method_a", "method_b", "minimum_hz_a", "maximum_hz_a", "minimum_hz_b", "maximum_hz_b", "measurement_id", "source", "source_unit", "response_unit", "h1_spectrum_fingerprint", "policy_a", "policy_b", "policy_noise_confirmed_a", "policy_noise_confirmed_b", "refinement_adopted_a", "refinement_adopted_b", "result_origin_a", "result_origin_b"];
    private static object?[] SingleVersionMetadata(ModalVersionComparison c)
    {
        var a = c.A; var b = c.B; var m = a.Snapshot.SelectedMeasurement;
        return [Schema, a.Name, b.Name, a.Id.ToString(), b.Id.ToString(), ModalAnalysisVersion.InputIdentityAlgorithm, a.InputIdentity, b.InputIdentity,
            a.Method, b.Method, a.MinimumHz, a.MaximumHz, b.MinimumHz, b.MaximumHz, m.Definition.Id.ToString(), m.Data.Frf!.Source,
            m.Data.Frf.SourceUnit.Symbol, "m/N", m.Data.SignalTransfer?.Spectrum.Fingerprint,
            a.Single!.CandidateReview?.Data.Options.Algorithm ?? "legacy-stability", b.Single!.CandidateReview?.Data.Options.Algorithm ?? "legacy-stability",
            a.Single.CandidateReview?.Data.Options.NoiseAssumptionsConfirmed, b.Single.CandidateReview?.Data.Options.NoiseAssumptionsConfirmed, a.Single.RefinementAdopted, b.Single.RefinementAdopted, a.Single.ResultOrigin, b.Single.ResultOrigin];
    }
    public static ResultExport PrepareSingleVersionCurves(ModalVersionComparison c)
    {
        var curves = c.SingleCurves(); var metadata = SingleVersionMetadata(c);
        string[] columns = [..SingleVersionHeaders, "comparison_status", "frequency_hz", "input_real", "input_imaginary", "a_available", "a_real", "a_imaginary", "a_residual_real", "a_residual_imaginary", "a_residual_magnitude", "b_available", "b_real", "b_imaginary", "b_residual_real", "b_residual_imaginary", "b_residual_magnitude"];
        return new(new(ExportSource.AdvancedModes, ExportContent.Comparison, ExportFormat.Csv), columns, () => curves.Select(r =>
        {
            var ra = r.Input - r.A; var rb = r.Input - r.B;
            return (object?[]) [..metadata, c.SingleCurveStatus, r.FrequencyHz, r.Input.Real, r.Input.Imaginary,
                r.A.HasValue, r.A?.Real, r.A?.Imaginary, ra?.Real, ra?.Imaginary, ra?.Magnitude,
                r.B.HasValue, r.B?.Real, r.B?.Imaginary, rb?.Real, rb?.Imaginary, rb?.Magnitude];
        }), null, FrfUnit.MetresPerNewton, "单响应版本重构与复残差；各自频段之外留空，按各版本的精修采用状态取值");
    }
    public static ResultExport PrepareSingleVersionCandidates(ModalVersionComparison c)
    {
        var changes = c.CandidateChanges(); var metadata = SingleVersionMetadata(c);
        string[] columns = [..SingleVersionHeaders, "comparison_status", "pole_key", "frequency_hz", "order", "status_a", "status_b", "selected_a", "selected_b", "status_changed", "selection_changed", "changed", "reason_a", "reason_b"];
        return new(new(ExportSource.AdvancedModes, ExportContent.Stability, ExportFormat.Csv), columns, () => changes.Select(r =>
            (object?[]) [..metadata, c.CandidateComparisonStatus, r.Key, r.FrequencyHz, r.Order, r.StatusA, r.StatusB, r.SelectedA, r.SelectedB, r.StatusChanged, r.SelectionChanged, r.Changed, r.ReasonA, r.ReasonB]),
            null, FrfUnit.MetresPerNewton, "相同输入与扫描的逐阶候选状态对照；不自动对应不同扫描或认定物理模态");
    }
}
