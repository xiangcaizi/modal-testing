using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Storage.Exports;
public sealed partial class ResultExport
{
    private static ResultExport PreparePolyreference(ModalProject project, ResultExportRequest request)
    {
        var result = project.Polyreference ?? throw new ArgumentException("尚无多参考识别结果。");
        if (request.Format != ExportFormat.Csv || request.Content is not (ExportContent.Stability or ExportContent.Parameters or ExportContent.Comparison or ExportContent.Shapes) ||
            request.MinimumHz is not null || request.MaximumHz is not null || request.Unit is not null && request.Unit != FrfUnit.MetresPerNewton)
            throw new ArgumentException("多参考识别按已计算频段导出 SI 参数、扫描、复分量或重构 CSV。");
        if (request.Content != ExportContent.Stability && result.Reconstruction is null) throw new ArgumentException("请先重构所选候选。");
        var scan = result.Scan; var input = scan.Input; var options = scan.Options; var fit = result.Reconstruction;
        string[] common = ["algorithm", "input_fingerprint", "minimum_hz", "maximum_hz", "minimum_degree", "maximum_degree", "frequency_tolerance", "damping_tolerance", "participation_mac_minimum", "stable_transitions_required", "reference_singular_ratio", "response_dofs", "reference_dofs", "measurement_ids_row_major", "measurement_names_row_major", "source_row_major", "warning"];
        object?[] metadata = [PolyreferenceModalResult.Algorithm, input.Fingerprint, input.MinimumHz, input.MaximumHz, options.MinimumDegree, options.MaximumDegree,
            options.FrequencyTolerance, options.DampingTolerance, options.ParticipationMacMinimum, options.StableTransitions, scan.ReferenceSingularRatio,
            string.Join(";", input.Layout.Rows.Select(d => d.Label)), string.Join(";", input.Layout.Columns.Select(d => d.Label)),
            string.Join(";", input.Measurements.Select(m => m.Definition.Id)), string.Join(";", input.Measurements.Select(m => m.Definition.Name)),
            string.Join(";", input.Measurements.Select(m => m.Data.Frf!.Source)),
            "重复簇分量基底不唯一；稳定性不等于实测正确性；正轴 SI，无逐格归一化。" + string.Join(";", input.Measurements.SelectMany(m => m.Data.SignalTransfer?.Spectrum.Warnings ?? []))];
        if (options.DampingRange is { } initialRange)
        {
            common = [..common, "candidate_minimum_damping_percent", "candidate_maximum_damping_percent"];
            metadata = [..metadata, 100 * initialRange.MinimumRatio, 100 * initialRange.MaximumRatio];
        }
        object?[] Row(params object?[] values) => [.. metadata, .. values];
        string[] headers; Func<IEnumerable<object?[]>> rows;
        if (request.Content == ExportContent.Stability)
        {
            headers = [.. common, "degree", "companion_dimension", "effective_rank", "equation_relative_error", "failure", "pole_key", "frequency_hz", "damping_ratio", "previous_index", "frequency_change", "damping_change", "participation_mac", "stable_transitions", "repeated_cluster", "eigenpair_residual", "reconstructed", "reference_dof", "participation_real", "participation_imaginary"];
            headers = [.. headers, "group_algorithm", "group_distance_tolerance", "group_rank_tolerance", "group_key", "group_members", "group_rank", "group_previous", "group_frequency_change", "group_damping_change", "group_mean_subspace_overlap", "group_parameter_transitions", "group_stable_transitions", "group_recommended", "group_reason"];
            object?[] GroupValues(string? key)
            {
                var g = scan.Groups.FirstOrDefault(g => key is not null && g.Members.Contains(key));
                return [PolyreferenceGroupAssessment.Algorithm, PolyreferenceGroupAssessment.ClusterTolerance, PolyreferenceGroupAssessment.RankTolerance,
                    g?.Key, g is null ? null : string.Join(";", g.Members), g?.ParticipationRank, g?.PreviousKey, g?.FrequencyChange, g?.DampingChange,
                    g?.SubspaceOverlap, g?.ParameterTransitions, g?.StableTransitions, g?.Recommended, g?.Reason];
            }
            rows = () => scan.Orders.SelectMany(o => o.Poles.Count == 0
                ? new[] { Row(o.Degree, o.CompanionDimension, o.EffectiveRank, o.EquationRelativeError, o.Failure, null, null, null, null, null, null, null, null, null, null, null, null, null, null).Concat(GroupValues(null)).ToArray() }
                : o.Poles.SelectMany(p => p.Participation.Select((z, j) => Row(o.Degree, o.CompanionDimension, o.EffectiveRank, o.EquationRelativeError, o.Failure,
                    p.Key, p.FrequencyHz, p.DampingRatio, p.PreviousIndex, p.FrequencyChange, p.DampingChange, p.ParticipationMac, p.StableTransitions, p.RepeatedCluster,
                    p.EigenpairResidual, fit?.Selected.Any(s => s.Key == p.Key) == true, input.Layout.Columns[j].Label, z.Real, z.Imaginary).Concat(GroupValues(p.Key)).ToArray())));
        }
        else if (request.Content == ExportContent.Comparison)
        {
            headers = [.. common, "measurement_id", "measurement_name", "response_dof", "reference_dof", "frequency_hz", "input_real_m_per_n", "input_imaginary_m_per_n", "fitted_real_m_per_n", "fitted_imaginary_m_per_n", "residual_real_m_per_n", "residual_imaginary_m_per_n", "relative_error_percent"];
            rows = () => input.Measurements.SelectMany((m, c) => input.Frequencies.Select((f, k) =>
            {
                var actual = input.Values[c][k]; var predicted = fit!.Samples[c][k]; var residual = actual - predicted;
                return Row(m.Definition.Id.ToString(), m.Definition.Name, input.Layout.Rows[c / input.Layout.Columns.Count].Label, input.Layout.Columns[c % input.Layout.Columns.Count].Label,
                    f, actual.Real, actual.Imaginary, predicted.Real, predicted.Imaginary, residual.Real, residual.Imaginary, 100 * fit.RelativeErrors[c]);
            }));
        }
        else if (request.Content == ExportContent.Shapes)
        {
            headers = [.. common, "pole_key", "frequency_hz", "damping_ratio", "response_dof", "relative_real", "relative_imaginary", "relative_magnitude", "relative_phase_deg", "repeated_cluster", "normalization"];
            rows = () => fit!.Selected.SelectMany((p, i) => input.Layout.Rows.Select((d, j) =>
            {
                var z = fit.RelativeComponent(i, j);
                return Row(p.Key, p.FrequencyHz, p.DampingRatio, d.Label, z.Real, z.Imaginary, z.Magnitude, z.Magnitude == 0 ? null : z.Phase * 180 / Math.PI,
                    p.RepeatedCluster, "最大输出分量归一到 1+0i；非质量归一化，不用于实振型动画");
            }));
        }
        else
        {
            headers = [.. common, "pole_key", "degree", "frequency_hz", "damping_ratio", "damping_percent", "repeated_cluster", "stable_transitions", "measurement_id", "response_dof", "reference_dof", "participation_real", "participation_imaginary", "residue_real_m_per_n_s", "residue_imaginary_m_per_n_s", "upper_residual_m_per_n", "lower_residual_m_per_n_s2", "relative_error_percent"];
            rows = () => fit!.Selected.SelectMany((p, i) => input.Measurements.Select((m, c) =>
            {
                var reference = c % input.Layout.Columns.Count; var response = c / input.Layout.Columns.Count;
                var l = p.Participation[reference]; var residue = fit.Components[response][i] * l;
                return Row(p.Key, p.Degree, p.FrequencyHz, p.DampingRatio, p.DampingRatio * 100, p.RepeatedCluster, p.StableTransitions,
                    m.Definition.Id.ToString(), input.Layout.Rows[response].Label, input.Layout.Columns[reference].Label, l.Real, l.Imaginary, residue.Real, residue.Imaginary,
                    fit.UpperResiduals[c], fit.LowerResiduals[c], 100 * fit.RelativeErrors[c]);
            }));
        }
        return new(request, headers, rows, null, FrfUnit.MetresPerNewton, "多参考 pLSCF · 已计算输入与已提交重构");
    }
}
