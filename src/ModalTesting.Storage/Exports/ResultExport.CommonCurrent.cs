using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Storage.Exports;

public sealed partial class ResultExport
{
    private static ResultExport PrepareCommonCurrent(ModalProject project, ResultExportRequest request)
    {
        if (request.Format != ExportFormat.Csv || request.Unit is not null || request.MinimumHz is not null || request.MaximumHz is not null || request.ResultSelection != DynamicsResultSelection.Original)
            throw new ArgumentException("共同模态使用当前已计算结果、完整频段和 SI 单位，以 CSV 输出。");
        var model = request.Source switch
        {
            ExportSource.AdvancedSharedModes => CommonModalSnapshot.From(project.AdvancedSharedModal ?? throw new ArgumentException("尚无共享极点结果。")),
            ExportSource.PolyreferenceModes => CommonModalSnapshot.From(project.Polyreference ?? throw new ArgumentException("尚无多参考结果。")),
            _ => throw new ArgumentException("当前共同模态导出来源无效。")
        };
        var chinese = request.TableLanguage == DynamicsTableLanguage.Chinese;
        string[] Headers(string[] zh, string[] en) => chinese ? zh : en;
        var common = Headers(["结果来源", "输入校验", "算法", "频段下限 Hz", "频段上限 Hz", "结果说明", "精修初值", "迭代次数", "停止原因", "初值目标误差", "最终目标误差"],
            ["result_kind", "input_fingerprint", "algorithm", "minimum_hz", "maximum_hz", "review", "seed_source", "iterations", "stop_reason", "initial_objective_error", "final_objective_error"]);
        object?[] metadata = [chinese ? model.Label : model.Kind.ToString(), model.Fingerprint, model.Algorithm, model.MinimumHz, model.MaximumHz, model.Review,
            model.Search is not { } search ? null : chinese ? search.SeedSource == "previous" ? "上次精修" : "原重构" : search.SeedSource,
            model.Search?.Iterations, chinese ? model.Search?.Stop switch { SharedRefinementStop.Converged => "满足数值停止条件", SharedRefinementStop.NoProgress => "未找到进一步下降", SharedRefinementStop.Boundary => "触及搜索边界", SharedRefinementStop.IterationLimit => "达到迭代上限", _ => null } : model.Search?.Stop.ToString(),
            model.Search?.InitialError, model.Search?.FinalError];
        string[] headers;
        Func<IEnumerable<object?[]>> rows;
        if (request.Content == ExportContent.CommonParameters)
        {
            headers = [..common, ..Headers(["模态序号", "模态标识", "频率 Hz", "阻尼比", "阻尼 %", "频率下限 Hz", "频率上限 Hz", "阻尼下限 %", "阻尼上限 %", "频率边界状态", "阻尼边界状态"], ["mode", "mode_key", "frequency_hz", "damping_ratio", "damping_percent", "frequency_min_hz", "frequency_max_hz", "damping_min_percent", "damping_max_percent", "frequency_bound_state", "damping_bound_state"])];
            if (model.Kind == CommonModalResultKind.RealModal)
                headers = [..headers, ..Headers(["参考自由度", "测点等效质量 kg", "阻尼系数 N·s/m", "刚度 N/m", "归一化说明"], ["reference_dof", "modal_mass_kg", "damping_ns_per_m", "stiffness_n_per_m", "normalization"]), ..model.Components.Where(c => c.Number == 1).Select(c => (chinese ? "振型分量 φ · " : "phi ") + c.Response)];
            else
                headers = [..headers, ..Headers(["归一化参考", "参数说明"], ["normalization_reference", "parameter_note"]),
                    ..model.Components.Where(c => c.Number == 1).SelectMany(c => Headers(["振型实部 φ · " + c.Response, "振型虚部 φ · " + c.Response], ["phi_real " + c.Response, "phi_imaginary " + c.Response]))];
            if (model.IsSingleReferenceReal)
                headers = [..headers, ..model.Channels.SelectMany(c => Headers(
                    [$"实贡献 1/kg · {c.Name}", $"传递等效质量 kg · {c.Name}", $"传递等效阻尼 N·s/m · {c.Name}", $"传递等效刚度 N/m · {c.Name}", $"换算说明 · {c.Name}"],
                    [$"real_coefficient {c.Definition.Id}", $"transfer_mass_kg {c.Definition.Id}", $"transfer_damping_ns_per_m {c.Definition.Id}", $"transfer_stiffness_n_per_m {c.Definition.Id}", $"conversion_note {c.Definition.Id}"]))];
            rows = () => model.Modes.Select(m =>
            {
                var b = model.Search?.Boundaries.Single(v => v.PoleKey == m.Key);
                object? State(ModalBoundState? state) => !chinese ? state?.ToString() : state switch { ModalBoundState.Fixed => "固定", ModalBoundState.Lower => "达到下限", ModalBoundState.Upper => "达到上限", ModalBoundState.Interior => "范围内", _ => null };
                object?[] row = [..metadata, m.Number, m.Key, m.FrequencyHz, m.DampingRatio, m.DampingPercent,
                    b?.Bounds.MinimumFrequencyHz, b?.Bounds.MaximumFrequencyHz, b?.Bounds.MinimumDampingRatio * 100, b?.Bounds.MaximumDampingRatio * 100, State(b?.FrequencyState), State(b?.DampingState)];
                if (model.Kind != CommonModalResultKind.RealModal)
                    return [..row, model.Components.First(c => c.Number == m.Number).Reference,
                        chinese ? "相对复振型分量与频率、阻尼同时输出；当前复数模型没有实模态 m/c/k" : "Relative complex components; real-modal m/c/k are not defined for this complex result",
                        ..model.Components.Where(c => c.Number == m.Number).SelectMany(c => new object?[] { c.Real, c.Imaginary })];
                row = [..row, m.Reference, m.MassKg, m.DampingNsPerM, m.StiffnessNPerM,
                    chinese ? m.Normalization : m.MassKg is null ? "Common m/c/k undetermined; relative components only. See driving-point conditions." : "Reference component +1 per mode; retain participation components",
                    ..model.Components.Where(c => c.Number == m.Number).Select(c => (object?)c.Real)];
                if (model.IsSingleReferenceReal)
                    row = [..row, ..model.Channels.SelectMany(c =>
                    {
                        var a = c.Contributions.Single(v => v.Number == m.Number).RealCoefficient!.Value;
                        var w = 2 * Math.PI * m.FrequencyHz;
                        var mass = a == 0 ? null : CommonModalSnapshot.Finite(1 / a);
                        var damping = mass is { } dm ? CommonModalSnapshot.Finite(2 * m.DampingRatio * w * dm) : null;
                        var stiffness = mass is { } km ? CommonModalSnapshot.Finite(w * w * km) : null;
                        if (mass is null || damping is null || stiffness is null) mass = damping = stiffness = null;
                        return new object?[] { a, mass, damping, stiffness, chinese ? mass is null ? "贡献为零或换算溢出" : "保留测量符号；仅对应本条频响，不是共同模态质量" : mass is null ? "Zero coefficient or numerical overflow" : "Signed transfer equivalent for this FRF only; not the common modal mass" };
                    })];
                return row;
            });
        }
        else if (request.Content == ExportContent.CommonShapes)
        {
            headers = [..common, ..Headers(["模态序号", "频率 Hz", "响应自由度", "归一化参考", "振型实部 φ", "振型虚部 φ", "振型幅值 |φ|", "振型相位 °", "振型类型", "坐标约定", "归一化说明"],
                ["mode", "frequency_hz", "response_dof", "normalization_reference", "component_real", "component_imaginary", "component_magnitude", "component_phase_deg", "shape_kind", "coordinates", "normalization"])];
            rows = () => model.Components.Select(c => (object?[])[..metadata, c.Number, model.Modes[c.Number - 1].FrequencyHz, c.Response, c.Reference, c.Real, c.Imaginary, c.Magnitude, c.PhaseDegrees,
                chinese ? model.Kind == CommonModalResultKind.RealModal ? "实振型" : "相对复振型" : model.Kind == CommonModalResultKind.RealModal ? "real" : "relative_complex",
                chinese ? "正坐标；仅包含已测自由度；φ 无量纲" : "Positive coordinates; measured DOFs only; dimensionless phi",
                chinese ? model.Kind == CommonModalResultKind.RealModal ? model.Modes[c.Number - 1].Normalization : "参考分量归一为 1；不是质量归一化" : "Reference component +1 per mode; use the matching modal parameters"]);
        }
        else
        {
            var channelHeaders = Headers(["频响项标识", "频响项", "响应自由度", "激励自由度", "坐标约定", "逐频响误差 %"],
                ["measurement_id", "measurement_name", "response_dof", "excitation_dof", "coordinates", "channel_error_percent"]);
            object?[] Channel(CommonModalChannel c) => [..metadata, c.Definition.Id.ToString("D"), c.Name, c.Response, c.Excitation, c.Coordinates, c.ErrorPercent];
            if (request.Content == ExportContent.CommonContributions)
            {
                headers = [..common, ..channelHeaders, ..Headers(["模态序号", "频率 Hz", "阻尼比", "极点实部 1/s", "极点虚部 1/s", "留数实部 m/(N·s)", "留数虚部 m/(N·s)", "实贡献系数 1/kg", "高频残余 m/N", "低频残余 1/kg"],
                    ["mode", "frequency_hz", "damping_ratio", "pole_real", "pole_imaginary", "residue_real", "residue_imaginary", "real_coefficient", "upper_residual", "lower_residual"])];
                rows = () => model.Channels.SelectMany(c => c.Contributions.Select(v => { var m = model.Modes[v.Number - 1]; return (object?[])[..Channel(c), v.Number, m.FrequencyHz, m.DampingRatio, m.Pole.Real, m.Pole.Imaginary, v.Residue.Real, v.Residue.Imaginary, v.RealCoefficient, c.UpperResidual, c.LowerResidual]; }));
            }
            else
            {
                headers = [..common, ..channelHeaders, ..Headers(["频率 Hz", "实测实部 m/N", "实测虚部 m/N", "拟合实部 m/N", "拟合虚部 m/N", "实测幅值 m/N", "拟合幅值 m/N", "实测相位 °", "拟合相位 °", "残差实部 m/N", "残差虚部 m/N"],
                    ["frequency_hz", "input_real", "input_imaginary", "fitted_real", "fitted_imaginary", "input_magnitude", "fitted_magnitude", "input_phase_deg", "fitted_phase_deg", "residual_real", "residual_imaginary"])];
                rows = () => model.Channels.SelectMany(c => c.Input.Select((s, i) => { var f = c.Samples[i]; var residual = s.Value - f.Value;
                    return (object?[])[..Channel(c), s.FrequencyHz, s.Value.Real, s.Value.Imaginary, f.Value.Real, f.Value.Imaginary, s.Magnitude, f.Magnitude,
                        s.Magnitude == 0 ? null : s.Value.Phase * 180 / Math.PI, f.Magnitude == 0 ? null : f.Value.Phase * 180 / Math.PI, residual.Real, residual.Imaginary]; }));
            }
        }
        if (request.Content == ExportContent.CommonParameters)
        {
            // Put the values people use first; keep reproducibility metadata in the same file.
            var oldHeaders = headers; var oldRows = rows;
            var important = Headers(["模态序号", "频率 Hz", "阻尼比", "阻尼 %", "参考自由度", "测点等效质量 kg", "阻尼系数 N·s/m", "刚度 N/m", "归一化说明", "归一化参考", "参数说明"],
                ["mode", "frequency_hz", "damping_ratio", "damping_percent", "reference_dof", "modal_mass_kg", "damping_ns_per_m", "stiffness_n_per_m", "normalization", "normalization_reference", "parameter_note"]);
            var first = important.Select(h => Array.IndexOf(oldHeaders, h)).Where(i => i >= 0).ToArray();
            var order = first.Concat(Enumerable.Range(0, headers.Length).Where(i => !first.Contains(i) && i >= common.Length)).Concat(Enumerable.Range(0, common.Length)).ToArray();
            headers = order.Select(i => oldHeaders[i]).ToArray();
            rows = () => oldRows().Select(row => order.Select(i => row[i]).ToArray());
        }
        return new(request, headers, rows, null, FrfUnit.MetresPerNewton, model.Label + " · 当前共同模态结果");
    }
}
