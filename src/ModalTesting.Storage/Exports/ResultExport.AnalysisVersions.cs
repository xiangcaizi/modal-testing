using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Storage.Exports;
public sealed partial class ResultExport
{
    public static ResultExport PrepareVersionComparison(ModalVersionComparison comparison, string? keyA, string? keyB)
    {
        var a = comparison.A; var b = comparison.B;
        var modeA = a.Modes.SingleOrDefault(m => m.Key == keyA); var modeB = b.Modes.SingleOrDefault(m => m.Key == keyB);
        var paired = comparison.InputsMatch && modeA is not null && modeB is not null;
        var ids = a.Errors.Keys.Union(b.Errors.Keys).ToArray();
        string[] headers = ["version_a", "version_b", "id_a", "id_b", "input_a", "input_b", "method_a", "method_b", "minimum_hz_a", "maximum_hz_a", "minimum_hz_b", "maximum_hz_b", "status", "manual_pole_a", "manual_pole_b", "frequency_hz_a", "frequency_hz_b", "frequency_delta_hz_b_minus_a", "damping_ratio_a", "damping_ratio_b", "damping_delta_percentage_points", "measurement_id", "error_percent_a", "error_percent_b", "error_delta_percentage_points"];
        headers = [.. headers, "input_identity_algorithm", "single_result_origin_a", "single_result_origin_b", "single_refinement_adopted_a", "single_refinement_adopted_b"];
        return new(new(a.IsSingle ? ExportSource.AdvancedModes : a.Snapshot.Polyreference is not null ? ExportSource.PolyreferenceModes : ExportSource.AdvancedSharedModes, ExportContent.Comparison, ExportFormat.Csv), headers, () => ids.Select(id =>
        {
            var ea = a.Errors.GetValueOrDefault(id); var eb = b.Errors.GetValueOrDefault(id);
            return new object?[] { a.Name, b.Name, a.Id.ToString(), b.Id.ToString(), a.InputIdentity, b.InputIdentity, a.Method, b.Method, a.MinimumHz, a.MaximumHz, b.MinimumHz, b.MaximumHz,
                comparison.Status, modeA?.Key, modeB?.Key, modeA?.FrequencyHz, modeB?.FrequencyHz, paired ? modeB!.FrequencyHz - modeA!.FrequencyHz : null,
                modeA?.DampingRatio, modeB?.DampingRatio, paired ? 100 * (modeB!.DampingRatio - modeA!.DampingRatio) : null,
                id.ToString(), 100 * ea, 100 * eb, comparison.ErrorsComparable ? 100 * (eb - ea) : null, ModalAnalysisVersion.InputIdentityAlgorithm,
                a.Single?.ResultOrigin, b.Single?.ResultOrigin, a.Single?.RefinementAdopted, b.Single?.RefinementAdopted };
        }), null, FrfUnit.MetresPerNewton, "命名分析版本人工对照；差值 B−A，不自动判定同一物理模态");
    }
}
