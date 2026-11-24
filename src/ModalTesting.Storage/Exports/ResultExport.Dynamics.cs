using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Storage.Exports;

public sealed partial class ResultExport
{
    public DynamicsModelExport? Dynamics { get; private init; }
    private static ResultExport PrepareDynamics(ModalProject project, ResultExportRequest request)
    {
        if (request.Source != ExportSource.AdvancedModes || request.Unit is not null || request.MinimumHz is not null || request.MaximumHz is not null ||
            request.Format != (request.Content == ExportContent.DynamicsPackage ? ExportFormat.Zip : ExportFormat.Csv))
            throw new ArgumentException("动力学导出使用已保存的高级识别结果、SI 单位和完整拟合频段；参数/曲线为 CSV，模型包为 ZIP。");
        var model = new DynamicsModelExport(project.SelectedMeasurement, request.ResultSelection);
        var parameters = request.Content != ExportContent.DynamicsComparison;
        return new(request, parameters ? DynamicsParameterHeaders : DynamicsCurveHeaders,
            () => parameters ? DynamicsParameterRows(model) : DynamicsCurveRows(model), null, FrfUnit.MetresPerNewton,
            model.Selection == DynamicsResultSelection.Original ? "原识别结果" : model.AdoptionEligible == true ? "本次精修结果 · 满足采用条件" : "本次精修结果 · 需复核") { Dynamics = model };
    }
    internal static readonly string[] DynamicsParameterHeaders = ["mode_number", "frequency_hz", "damping_ratio", "pole_real_per_s", "pole_imaginary_per_s",
        "residue_real_m_per_n_s", "residue_imaginary_m_per_n_s", "model_upper_residual_m_per_n", "model_lower_residual_m_per_n_s2",
        "effective_mass_kg", "effective_stiffness_n_per_m", "effective_damping_n_s_per_m", "physical_parameter_status",
        "result_origin", "review_status", "response_point", "response_direction", "excitation_point", "excitation_direction", "minimum_hz", "maximum_hz", "relative_complex_error", "review_reason"];
    internal static IEnumerable<object?[]> DynamicsParameterRows(DynamicsModelExport d) => d.Modes.Select(m => (object?[])
        [m.Number, m.FrequencyHz, m.DampingRatio, m.PoleRealPerSecond, m.PoleImaginaryPerSecond, m.ResidueRealMPerNs, m.ResidueImaginaryMPerNs,
            d.UpperResidualMPerN, d.LowerResidualMPerNs2, m.EffectiveMassKg, m.EffectiveStiffnessNPerM, m.EffectiveDampingNsPerM, m.PhysicalParameterStatus,
            d.ResultOrigin, d.ReviewStatus, d.Definition.Response.Code, d.Definition.Response.Direction.ToString(), d.Definition.Excitation.Code, d.Definition.Excitation.Direction.ToString(), d.MinimumHz, d.MaximumHz, d.RelativeComplexError, d.ReviewReason]);
    internal static readonly string[] DynamicsCurveHeaders = ["frequency_hz", "measured_real_m_per_n", "measured_imaginary_m_per_n",
        "model_real_m_per_n", "model_imaginary_m_per_n", "measured_magnitude_m_per_n", "model_magnitude_m_per_n",
        "measured_phase_deg", "model_phase_deg", "residual_real_m_per_n", "residual_imaginary_m_per_n", "result_origin", "review_status"];
    internal static IEnumerable<object?[]> DynamicsCurveRows(DynamicsModelExport d) => d.Measured.Select((s, i) =>
    {
        var fitted = d.Fitted[i].Value; var residual = s.Value - fitted;
        return (object?[])[s.FrequencyHz, s.Value.Real, s.Value.Imaginary, fitted.Real, fitted.Imaginary, s.Magnitude, fitted.Magnitude,
            s.Magnitude == 0 ? null : s.Value.Phase * 180 / Math.PI, fitted.Magnitude == 0 ? null : fitted.Phase * 180 / Math.PI,
            residual.Real, residual.Imaginary, d.ResultOrigin, d.ReviewStatus];
    });
}
