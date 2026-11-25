using ModalTesting.Core.Models;

namespace ModalTesting.Storage.Exports;

/// <summary>Human-readable companion tables; machine model keys and numeric values stay unchanged.</summary>
internal static class DynamicsTableText
{
    private static readonly IReadOnlyDictionary<string, string> ColumnNames = new Dictionary<string, string>
    {
        ["search_frequency_min_hz"]="搜索频率下限 (Hz)", ["search_frequency_max_hz"]="搜索频率上限 (Hz)",
        ["search_damping_min_ratio"]="搜索阻尼下限 (无量纲)", ["search_damping_max_ratio"]="搜索阻尼上限 (无量纲)",
        ["parameter_bound_status"]="逐阶边界状态", ["solver_stop"]="求解停止原因", ["solver_iterations"]="迭代次数", ["seed_source"]="精修初值来源", ["initial_relative_complex_error"]="本次初值目标误差 (比例)", ["search_objective"]="精修目标",
        ["contribution_per_kg"] = "带符号贡献系数 a (1/kg)", ["equivalent_mass_kg"] = "等效质量 m (kg)",
        ["equivalent_damping_n_s_per_m"] = "等效阻尼 c (N·s/m)", ["equivalent_stiffness_n_per_m"] = "等效刚度 k (N/m)", ["conversion_status"] = "换算状态",
        ["mode_number"] = "模态序号", ["frequency_hz"] = "固有频率 (Hz)", ["damping_ratio"] = "阻尼比 (无量纲)",
        ["pole_real_per_s"] = "极点实部 (1/s)", ["pole_imaginary_per_s"] = "极点虚部 (1/s)",
        ["residue_real_m_per_n_s"] = "留数实部 (m/(N·s))", ["residue_imaginary_m_per_n_s"] = "留数虚部 (m/(N·s))",
        ["model_upper_residual_m_per_n"] = "模型高频残余项 (m/N)", ["model_lower_residual_m_per_n_s2"] = "模型低频残余项 (m/(N·s²))",
        ["effective_mass_kg"] = "测点等效质量 (kg)", ["effective_stiffness_n_per_m"] = "测点等效刚度 (N/m)",
        ["effective_damping_n_s_per_m"] = "测点等效阻尼系数 (N·s/m)", ["physical_parameter_status"] = "质量参数说明",
        ["mass_kg"] = "质量 m (kg)", ["damping_n_s_per_m"] = "阻尼系数 c (N·s/m)", ["stiffness_n_per_m"] = "刚度 k (N/m)",
        ["input_gain"] = "输入参与系数", ["response_gain"] = "响应参与系数", ["normalization"] = "参数归一化方式",
        ["static_compliance_m_per_n"] = "模态静态柔度贡献 (m/N)", ["result_origin"] = "结果来源", ["review_status"] = "复核状态",
        ["response_point"] = "响应测点", ["response_direction"] = "响应方向", ["excitation_point"] = "激励测点", ["excitation_direction"] = "激励方向",
        ["minimum_hz"] = "拟合起始频率 (Hz)", ["maximum_hz"] = "拟合截止频率 (Hz)", ["relative_complex_error"] = "复数相对误差 (比例)",
        ["review_reason"] = "复核说明", ["interpretation"] = "参数含义", ["measurement_id"] = "测量编号", ["measurement_name"] = "测量名称",
        ["measured_real_m_per_n"] = "实测频响实部 (m/N)", ["measured_imaginary_m_per_n"] = "实测频响虚部 (m/N)",
        ["model_real_m_per_n"] = "模型频响实部 (m/N)", ["model_imaginary_m_per_n"] = "模型频响虚部 (m/N)",
        ["measured_magnitude_m_per_n"] = "实测频响幅值 (m/N)", ["model_magnitude_m_per_n"] = "模型频响幅值 (m/N)",
        ["measured_phase_deg"] = "实测相位 (°)", ["model_phase_deg"] = "模型相位 (°)",
        ["residual_real_m_per_n"] = "残差实部 (m/N)", ["residual_imaginary_m_per_n"] = "残差虚部 (m/N)"
    };

    public static string[] Headers(IReadOnlyList<string> headers, DynamicsModelExport model) => headers.Select(key => key switch
    {
        "frequency_hz" when headers == ResultExport.DynamicsCurveHeaders => "频率 (Hz)",
        "mass_kg" => model.RealFit?.Data.Basis == RealModalBasis.TransferUnitMass ? "归一化质量 m (kg)" : "测点等效质量 m (kg)",
        "damping_n_s_per_m" => model.RealFit?.Data.Basis == RealModalBasis.TransferUnitMass ? "归一化阻尼系数 c (N·s/m)" : "测点等效阻尼系数 c (N·s/m)",
        "stiffness_n_per_m" => model.RealFit?.Data.Basis == RealModalBasis.TransferUnitMass ? "归一化刚度 k (N/m)" : "测点等效刚度 k (N/m)",
        _ => ColumnNames[key]
    }).ToArray();

    public static IEnumerable<object?[]> Rows(IReadOnlyList<string> headers, IEnumerable<object?[]> rows) =>
        rows.Select(row => row.Select((value, i) => value is string text ? Translate(headers[i], text) : value).ToArray());

    private static string Translate(string column, string value) => column switch
    {
        "seed_source" => value switch {"original"=>"原重构","refinement"=>"复数精修","real-modal"=>"上次实模态精修","previous-complex"=>"上次复数精修",_=>value},
        "physical_parameter_status" => PhysicalReason(value),
        "result_origin" => value switch { "original-identification" => "原识别结果", "refinement" => "复数精修结果", "real-modal" => "实模态动力学结果", _ => value },
        "review_status" => value switch { "not-evaluated" => "未评估", "needs-review" => "需复核", "eligible-for-adoption" => "满足复数精修采用条件", "same-data-fit-satisfied" => "当前同批数据拟合条件满足", _ => value },
        "normalization" => value switch { "TransferUnitMass" => "单位质量归一化（m=1 kg，必须配合参与系数）", "DrivingPoint" => "同点同向测点等效参数（用户声明）", _ => value },
        "response_direction" or "excitation_direction" => value switch { "Unknown" => "未设置", "PositiveX" => "正 X", "NegativeX" => "负 X", "PositiveY" => "正 Y", "NegativeY" => "负 Y", "PositiveZ" => "正 Z", "NegativeZ" => "负 Z", _ => value },
        _ => value
    };

    public static string PhysicalReason(string value) => value switch
    {
        "available" => "满足同点同向实模态换算条件",
        "point-or-direction-not-driving-point" => "测点/方向未确定，或不满足同点同向条件",
        "complex-mode" => "一般复数留数不能直接换算实质量；需另做实模态拟合",
        "nonpositive-modal-coefficient" => "模态系数非正，不能直接换算正质量",
        "outside-numerical-range" => "换算超出数值范围",
        "declared-driving-point" => "用户声明同点同向的测点等效参数",
        "unit-mass-normalization-see-real-modal-parameters" => "单位质量归一化，参与系数见实模态参数",
        _ => value
    };
}
