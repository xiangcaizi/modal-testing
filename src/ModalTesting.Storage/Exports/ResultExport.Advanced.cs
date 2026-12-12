using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Storage.Exports;
public sealed partial class ResultExport
{
    private static ResultExport PrepareAdvanced(ModalProject project, ResultExportRequest request)
    {
        var result = project.SelectedMeasurement.Data.AdvancedModal ?? throw new ArgumentException("没有高级识别结果。");
        if (request.Content == ExportContent.CurrentParameters)
        {
            if (request.Format != ExportFormat.Csv || request.MinimumHz is not null || request.MaximumHz is not null || request.Unit is not null || result.Selected.Count == 0)
                throw new ArgumentException("当前采用参数使用 CSV 和列名固定单位，请先计算模态。");
            var definition = project.SelectedMeasurement.Definition;
            var refined = result.CurrentResult == SingleModalResultKind.ComplexRefinement ? result.Refinement : null;
            string[] headers = ["schema", "measurement_id", "measurement_name", "input_source", "input_fingerprint", "result_origin", "algorithm",
                "minimum_hz", "maximum_hz", "mode_number", "pole_key", "source_order", "frequency_hz", "damping_ratio", "damping_percent",
                "residue_real_m_per_n_s", "residue_imaginary_m_per_n_s", "upper_residual_m_per_n", "lower_residual_m_per_n_s2", "relative_error", ..SingleAdoptionHeaders];
            return new(request, headers, () => result.CurrentParameters.Select(p => (object?[])[Schema, definition.Id.ToString(), definition.Name,
                result.Input.Source, result.SourceFingerprint, result.CurrentResult == SingleModalResultKind.RealModal ? "real-modal" : refined is not null ? "adopted-refinement" : "original-reconstruction",
                result.CurrentResult == SingleModalResultKind.RealModal ? result.RealModal!.Data.Algorithm : refined?.Data.Algorithm ?? result.AlgorithmId, result.Options.MinimumHz, result.Options.MaximumHz,
                p.Number, p.PoleKey, p.SourceOrder, p.FrequencyHz, p.DampingRatio, p.DampingPercent, p.ResidueReal, p.ResidueImaginary,
                result.CurrentUpperResidual, result.CurrentLowerResidual,
                result.CurrentRelativeError, ..SingleAdoptionValues(result)]), null, FrfUnit.MetresPerNewton, "当前模态参数 · " + result.ResultOrigin);
        }
        if (request.Content is ExportContent.RefinementParameters or ExportContent.RefinementComparison) return PrepareSingleRefinement(result, project.SelectedMeasurement.Definition, request);
        return PrepareAdvancedRows(result, project.SelectedMeasurement.Definition, request, result.AlgorithmId, $"当前为单输入单响应 {result.Options.MethodLabel}。" + string.Join("\n",project.SelectedMeasurement.Data.SignalTransfer?.Spectrum.Warnings ?? []));
    }
    private static ResultExport PrepareAdvancedRows(AdvancedModalResult result, MeasurementDefinition definition, ResultExportRequest request, string algorithm, string warnings)
    {
        if (request.Format != ExportFormat.Csv || request.MinimumHz is not null || request.MaximumHz is not null || request.Unit is not null && request.Unit != FrfUnit.MetresPerNewton ||
            request.Content is not (ExportContent.Stability or ExportContent.Parameters or ExportContent.Comparison)) throw new ArgumentException("高级识别导出使用 CSV、SI 单位和已完成的扫描频段。");
        if (request.Content != ExportContent.Stability && result.Selected.Count == 0) throw new ArgumentException("请先选择极点并重构；扫描表可直接导出。");
        var o = result.Options;
        string[] common = ["schema","algorithm","input_source","input_fingerprint","measurement_id","measurement_name","minimum_hz","maximum_hz","minimum_order","maximum_order","frequency_tolerance_relative","damping_tolerance_relative","stable_transitions","relative_error","warnings"];
        object?[] metadata = [Schema,algorithm,result.Input.Source,result.SourceFingerprint,definition.Id.ToString(),definition.Name,o.MinimumHz,o.MaximumHz,o.MinimumOrder,o.MaximumOrder,o.FrequencyTolerance,o.DampingTolerance,o.StableTransitions,result.RelativeError,
            "跨阶次稳定不等于真实物理模态；" + warnings];
        if (o.DampingRange is { } initialRange)
        {
            common = [..common, "candidate_minimum_damping_percent", "candidate_maximum_damping_percent"];
            metadata = [..metadata, 100 * initialRange.MinimumRatio, 100 * initialRange.MaximumRatio];
        }
        object?[] Row(params object?[] values) => [..metadata,..values];
        string[] headers; Func<IEnumerable<object?[]>> rows;
        if (request.Content == ExportContent.Stability)
        {
            headers = [..common,"order","effective_rank","excluded_roots","failure","pole_key","frequency_hz","damping_ratio","stability","consecutive","previous_index","frequency_change_relative","damping_change_relative","selected"];
            rows = () => result.Orders.SelectMany(s => s.Poles.Count == 0 ? [Row(s.Order,s.EffectiveRank,s.ExcludedPoles,s.Failure,null,null,null,null,null,null,null,null,null)] : s.Poles.Select(p=>Row(s.Order,s.EffectiveRank,s.ExcludedPoles,s.Failure,p.Key,p.FrequencyHz,p.DampingRatio,p.Stability.ToString(),p.Consecutive,p.PreviousIndex,p.FrequencyChange,p.DampingChange,result.Selected.Any(r=>r.PoleKey==p.Key))));
        }
        else if (request.Content == ExportContent.Parameters)
        {
            headers = [..common,"pole_key","frequency_hz","damping_ratio","residue_real_m_per_n_s","residue_imaginary_m_per_n_s","upper_residual_m_per_n","lower_residual_m_per_n_s2"];
            rows = () => result.Selected.Select((r,i)=>Row(r.PoleKey,result.SelectedPoles[i].FrequencyHz,result.SelectedPoles[i].DampingRatio,r.Real,r.Imaginary,result.UpperResidual,result.LowerResidual));
        }
        else
        {
            headers = [..common,"frequency_hz","measured_real_m_per_n","measured_imaginary_m_per_n","reconstructed_real_m_per_n","reconstructed_imaginary_m_per_n","residual_real_m_per_n","residual_imaginary_m_per_n"];
            rows = () => result.Samples.Select((s,i)=>Row(s.FrequencyHz,result.Band[i].Value.Real,result.Band[i].Value.Imaginary,s.Value.Real,s.Value.Imaginary,result.ResidualSamples[i].Value.Real,result.ResidualSamples[i].Value.Imaginary));
        }
        if (algorithm == result.AlgorithmId && request.Content is ExportContent.Stability or ExportContent.Parameters)
        {
            var keyIndex = Array.IndexOf(headers, "pole_key"); var originalRows = rows;
            headers = [..headers, ..SingleCandidateHeaders];
            rows = () => originalRows().Select(row => (object?[])[..row, ..SingleCandidateValues(result, row[keyIndex] as string)]);
        }
        if (algorithm == result.AlgorithmId)
        {
            var originalRows = rows;
            headers = [..headers, ..SingleAdoptionHeaders];
            rows = () => originalRows().Select(row => (object?[])[..row, ..SingleAdoptionValues(result)]);
        }
        if (result.Options.Method == ModalIdentificationMethod.VectorFitting && request.Content == ExportContent.Stability)
        {
            var originalRows = rows; var orderIndex = Array.IndexOf(headers, "order"); var rankIndex = Array.IndexOf(headers, "effective_rank");
            headers = [..headers, "vf_iterations", "vf_best_iteration", "vf_relocation_rank", "vf_residue_rank", "vf_rational_relative_error", "vf_flipped_roots"];
            rows = () => originalRows().Select(row =>
            {
                var info = result.Orders.Single(o => o.Order == (int)row[orderIndex]!).VectorFitting;
                row[rankIndex] = null; // LSCF denominator rank does not describe the VF system.
                return (object?[])[..row, info?.Iterations, info?.BestIteration, info?.RelocationRank, info?.ResidueRank, info?.RationalRelativeError, info?.FlippedPoles];
            });
        }
        return new(request,headers,rows,null,FrfUnit.MetresPerNewton,$"{o.MethodLabel} · {o.MinimumHz:G8}—{o.MaximumHz:G8} Hz · {request.Content} · 原扫描/重构");
    }
}
