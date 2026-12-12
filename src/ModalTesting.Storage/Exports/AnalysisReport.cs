using System.Globalization;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;

namespace ModalTesting.Storage.Exports;

public sealed record ReportField(string Name, string Value, Guid? MeasurementId = null);
public sealed record ReportTable(string Title, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows);
public sealed record ReportTrace(string Label, IReadOnlyList<double?> Values);
public sealed record ReportChart(string Title, string Unit, IReadOnlyList<double> Frequencies, IReadOnlyList<ReportTrace> Traces);

/// <summary>One immutable, validated result scope. Draft fields and unrelated measurements never enter a report.</summary>
public sealed class AnalysisReport
{
    public const string Schema = "modal-analysis-report-v1";
    private AnalysisReport(ModalProject project, ExportSource source, string projectName, string projectState, string version,
        DateTimeOffset created, IReadOnlyList<ReportField> fields, IReadOnlyList<string> warnings,
        IReadOnlyList<ReportTable> tables, IReadOnlyList<ReportChart> charts, IReadOnlyList<Measurement> measurements)
    {
        Id = Guid.NewGuid(); Project = project; Source = source; ProjectName = projectName; ProjectState = projectState;
        SoftwareVersion = version; Created = created; Fields = fields; Warnings = warnings; Tables = tables; Charts = charts; Measurements = measurements;
    }
    public Guid Id { get; }
    public ModalProject Project { get; }
    public ExportSource Source { get; }
    public string ProjectName { get; }
    public string ProjectState { get; }
    public string SoftwareVersion { get; }
    public DateTimeOffset Created { get; }
    public IReadOnlyList<ReportField> Fields { get; }
    public IReadOnlyList<string> Warnings { get; }
    public IReadOnlyList<ReportTable> Tables { get; }
    public IReadOnlyList<ReportChart> Charts { get; }
    public IReadOnlyList<Measurement> Measurements { get; }
    public string InputFingerprint => Fields.Single(f => f.Name == "输入指纹").Value;

    public static AnalysisReport Prepare(ModalProject project, ExportSource source, string projectName, string projectState,
        string version, DateTimeOffset? created = null, CancellationToken token = default)
    {
        if (new[] { projectName, projectState, version }.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("报告标识信息不完整。");
        var shared = source == ExportSource.SharedModes;
        var raw = source is ExportSource.ImportedFrf or ExportSource.ImpactH1 or ExportSource.SignalH1;
        var export = ResultExport.Prepare(project, new(source, raw ? ExportContent.Curve : ExportContent.Parameters, ExportFormat.Csv));
        Dictionary<string, object?>[] Read(ResultExport e) => e.Rows().Select(r => e.Headers.Select((h, i) => (h, Value: r[i])).ToDictionary(p => p.h, p => p.Value)).ToArray();
        token.ThrowIfCancellationRequested();
        var firstValues = export.Rows().First();
        var rows = raw ? [export.Headers.Select((h, i) => (h, Value: firstValues[i])).ToDictionary(p => p.h, p => p.Value)] : Read(export);
        var first = rows[0];
        string Cell(string key) => first.TryGetValue(key, out var value) ? Format(value) : "未记录";
        var fields = new List<ReportField>
        {
            new("报告范围", shared ? "工程级共同模态；仅含参与拟合的测量项" : "当前测量项的所选来源；不汇总其他结果"),
            new("分析来源", SourceLabel(source)), new("输入指纹", Cell("input_fingerprint")), new("算法", Cell("algorithm")),
            new("频段 (Hz)", Cell("band_minimum_hz") + " - " + Cell("band_maximum_hz")),
            new("曲线单位", export.Unit.SiSymbol), new("数值约定", "报告表格保留最多 8 位有效数字；完整精度见现有 CSV 导出。残差为输入减拟合。")
        };
        if (!raw)
        {
            fields.Add(new("相对重构误差 (%)", Cell(shared ? "total_relative_error_percent" : "relative_error_percent")));
            fields.Add(new("变化量误差 (%)", Cell(shared ? "total_variation_error_percent" : "variation_error_percent")));
        }
        if (shared)
        {
            fields.Add(new("振型归一化", "按响应/参考方向修正；每阶最大绝对值归一化，锚点为正。"));
            fields.Add(new("归一化标识", SharedModalResult.Normalization));
            fields.Add(new("参考声明", "拟合时已确认同一结构状态、固定参考及相位、标定和方向约定。"));
            fields.Add(new("误差权重", "按全部测点 SI 复数残差计算；较强响应权重较大，需同时检查逐点误差。"));
        }
        if (project.MultiMode is { } joint && source == ExportSource.JointFit)
            fields.Add(new("扰动检查", joint.Assessment is null ? "未检查" : joint.Assessment.IsStable ? "固定阶数四次扰动通过；不等于真实结构验收或自动选阶" : "需复核"));
        var warnings = new List<string>();
        var warningText = Cell("warnings"); if (warningText is not ("" or "未记录")) warnings.AddRange(warningText.Split('\n'));
        warnings.Add("分析结果不构成实物验收结论；未检出提示不等于结果已验证。");
        if (shared) warnings.Add("仅为同轴相对实振型，未进行质量归一化；显示变形不代表真实位移。");
        var ids = shared ? project.SharedModal!.Input.Channels.Select(c => c.Definition.Id).ToArray() : [project.SelectedMeasurementId];
        var measurements = ids.Select(id => project.Measurements.Single(m => m.Definition.Id == id)).ToArray();
        var tables = new List<ReportTable>(); var charts = new List<ReportChart>();
        void Table(string title, Dictionary<string, object?>[] values, params (string Key, string Label)[] columns) =>
            tables.Add(new(title, Array.AsReadOnly(columns.Select(c => c.Label).ToArray()),
                Array.AsReadOnly(values.Select(r => (IReadOnlyList<string>)Array.AsReadOnly(columns.Select(c => Format(r[c.Key])).ToArray())).ToArray())));
        if (!raw)
        {
            Table("模态参数", rows, ("mode_number", "阶次"), ("frequency_hz", "频率 Hz"), ("damping_percent", "阻尼 %"));
            if (!shared) Table("拟合系数与背景", rows, ("mode_number", "阶次"), ("static_compliance_m_per_n", "柔度 m/N"), ("background_real_m_per_n", "背景实部 m/N"), ("background_imaginary_m_per_n", "背景虚部 m/N"));
            if (shared || source == ExportSource.JointFit)
                Table("已提交的初始频率", rows, ("mode_number", "阶次"), ("initial_frequency_hz", "初始频率 Hz"));
        }
        if (shared)
        {
            var shapes = Read(ResultExport.Prepare(project, new(source, ExportContent.Shapes, ExportFormat.Csv)));
            Table("相对振型与逐点误差", shapes, ("response_point", "测点"), ("mode_number", "阶次"), ("relative_component", "相对分量"), ("point_relative_error_percent", "重构误差 %"));
            Table("振型锚点", rows, ("mode_number", "阶次"), ("anchor_measurement_id", "锚点测量 ID"));
        }
        if (source == ExportSource.JointFit && project.MultiMode!.Assessment is not null)
            Table("固定阶数扰动检查", Read(ResultExport.Prepare(project, new(source, ExportContent.Stability, ExportFormat.Csv))),
                ("trial", "检查"), ("check_status", "状态"), ("detail", "说明"));
        void Chart(string title, string unit, IReadOnlyList<double> frequencies, params ReportTrace[] traces) =>
            charts.Add(new(title, unit, frequencies, Array.AsReadOnly(traces)));
        ReportTrace Trace(string name, IEnumerable<double?> values) => new(name, Array.AsReadOnly(values.ToArray()));
        foreach (var measurement in measurements)
        {
            token.ThrowIfCancellationRequested();
            var fieldStart = fields.Count;
            var d = measurement.Definition; var prefix = d.Name;
            fields.Add(new(prefix + " / 测量 ID", d.Id.ToString("D")));
            fields.Add(new(prefix + " / 响应点", Point(d.Response))); fields.Add(new(prefix + " / 激励点", Point(d.Excitation)));
            var spectral = source switch
            {
                ExportSource.ImpactH1 => measurement.Data.Spectra,
                ExportSource.ImpactFit => measurement.Data.SpectralFit?.Input.Spectrum,
                ExportSource.JointFit => measurement.Data.MultiMode?.SpectralInput?.Spectrum,
                ExportSource.SharedModes => project.SharedModal!.Input.Channels.Single(c => c.Definition.Id == d.Id).SpectralInput?.Spectrum,
                _ => null
            };
            var input = shared ? project.SharedModal!.Input.Channels.Single(c => c.Definition.Id == d.Id).Response :
                source == ExportSource.JointFit ? project.MultiMode!.Fit.Input : source == ExportSource.ImpactFit ? project.SpectralFit!.Fit.Input : project.Frf;
            if (spectral is null && measurement.Data.SignalTransfer is { } transfer)
            {
                var s = transfer.Spectrum.Source; var o = s.Options;
                fields.Add(new(prefix + " / 数据来源", (s.Header.Origin == Core.Signals.SignalOrigin.Simulation ? "模拟" : "硬件") + (s.Impacts is null ? "连续记录 H1" : "敲击分段 H1")));
                fields.Add(new(prefix + " / 记录身份", s.Header.Id.ToString("D")));
                fields.Add(new(prefix + " / H1 指纹", transfer.Spectrum.Fingerprint));
                fields.Add(new(prefix + " / 采样与处理", $"{s.Header.ActualRateHz:G9} Hz；选段 [{o.StartSample}, {o.StartSample + o.SampleCount})；{o.SegmentLength} 点；{s.DescribeProcessing()}；{s.DescribeAverages()}"));
                foreach (var index in new[] { o.Channel, s.ResponseChannel })
                { var calibration = o.Calibrations!.ForChannel(index); fields.Add(new(prefix + " / " + s.Header.Channels[index].Name, $"{s.Header.Channels[index].PhysicalChannel}；{calibration.Sensitivity:G9} {calibration.SensitivityLabel()}；传感器 {s.Setup(index)?.Sensor?.Name ?? "未记录"}")); }
                fields.Add(new(prefix + " / 转换", source == ExportSource.SignalH1 ? "原始加速度/力 H1；未转换为位移/力。" : "加速度/力除以 −(2πf)² 得到位移/力；未补零或插值。"));
                fields.Add(new(prefix + " / H1 质量", string.Join("\n", transfer.Spectrum.Warnings)));
                fields.Add(new(prefix + " / 归档 H1 频段统计", $"{transfer.MinimumHz:G9}—{transfer.MaximumHz:G9} Hz；" +
                    transfer.Spectrum.StatisticsForBand(transfer.MinimumHz, transfer.MaximumHz).Describe()));
                if (s.Impacts is { } review)
                {
                    fields.Add(new(prefix + " / 敲击识别", $"{transfer.Spectrum.AlgorithmId}；阈值 {review.Settings.TriggerNewtons:G6} N；预触发 {review.Settings.PreTriggerSamples} 点；尾部上限 {review.Settings.TailRatioLimit:G6}；触发前上限 {review.Settings.PreTriggerRatioLimit:G6}"));
                    fields.Add(new(prefix + " / 敲击复核", string.Join("\n", review.Candidates.Select(c => $"样本 {c.TriggerSample}：{c.Decision}；{c.Quality}；{c.Reason}"))));
                }
                Chart(prefix + (s.Impacts is null ? " / 连续 H1 相干" : " / 敲击 H1 相干"), "相干 γ² (无量纲)", Array.AsReadOnly(transfer.Spectrum.Bins.Select(b => b.FrequencyHz).ToArray()), Trace("相干", transfer.Spectrum.Bins.Select(b => b.Coherence)));
            }
            else if (spectral is null)
            {
                fields.Add(new(prefix + " / 数据来源", "导入 FRF；原始采集方式未记录，不能仅凭文件名判断模拟或实测。"));
                fields.Add(new(prefix + " / 来源标识", input!.Source));
                fields.Add(new(prefix + " / 原始单位", input.SourceUnit.Symbol + "；单位依据：" + (input.UnitOrigin == UnitOrigin.FileHeader ? "文件声明" : input.UnitOrigin == UnitOrigin.UserSelection ? "用户指定" : "计算转换")));
                fields.Add(new(prefix + " / 采样与标定", "未记录采样率、传感器型号、灵敏度和窗函数。相干不可用。"));
            }
            else
            {
                var records = SpectralAnalysis.AcceptedInputs(measurement.Data.Acquisition!);
                fields.Add(new(prefix + " / 数据来源", records.All(r => r.Origin == CaptureOrigin.Simulation) ? "模拟敲击" : "包含回放记录；不能据此认定实测"));
                fields.Add(new(prefix + " / H1 指纹", spectral.InputFingerprint));
                fields.Add(new(prefix + " / 采样", $"{spectral.Settings.SampleRateHz} Hz；{spectral.Settings.SampleCount} 点；分辨率 {Format(spectral.ResolutionHz)} Hz；{spectral.AverageCount} 次平均"));
                fields.Add(new(prefix + " / 处理", $"窗：{spectral.Options.Window}；去预触发均值：{spectral.Options.RemovePreTriggerMean}；预触发 {spectral.Settings.PreTriggerSamples} 点"));
                fields.Add(new(prefix + " / 传感器型号", "未记录；以下灵敏度是记录中的换算设置，不代表已完成实物标定。"));
                foreach (var record in records)
                {
                    var s = record.Settings;
                    fields.Add(new(prefix + " / 记录 " + record.Id.ToString("D"), $"{record.CapturedUtc:O}；{record.Origin}；来源 {record.Source}\n力 {Format(s.Force.VoltsPerUnit)} V/N，量程 {Format(s.Force.RangeVolts)} V；响应 {Format(s.Response.VoltsPerUnit)} V/(m/s²)，量程 {Format(s.Response.RangeVolts)} V；触发 {Format(s.TriggerNewtons)} N"));
                }
                if (!raw) fields.Add(new(prefix + " / H1 转换", "H位移 = -H加速度 / (2πf)²；" + SpectralFitInput.Conversion));
                var bins = spectral.Bins.Where(b => b.FrequencyHz >= (double)first["band_minimum_hz"]! && b.FrequencyHz <= (double)first["band_maximum_hz"]!).ToArray();
                if (bins.Any(b => b.Coherence is not null))
                    Chart(prefix + " / 相干", "相干 (无量纲)", Array.AsReadOnly(bins.Select(b => b.FrequencyHz).ToArray()), Trace("相干", bins.Select(b => b.Coherence)));
                else fields.Add(new(prefix + " / 相干", "该频段相干不可用，不补零、不以 1 代替。"));
            }
            if (raw)
            {
                var rawBins = source == ExportSource.SignalH1 ? measurement.Data.SignalTransfer!.Spectrum.Bins : spectral?.Bins;
                var frequencies = rawBins is null ? input!.Samples.Select(s => s.FrequencyHz) : rawBins.Select(b => b.FrequencyHz);
                var magnitudes = rawBins is null ? input!.Samples.Select(s => (double?)s.Magnitude) : rawBins.Select(b => b.Magnitude);
                Chart(prefix + " / " + SourceLabel(source), export.Unit.SiSymbol, Array.AsReadOnly(frequencies.ToArray()), Trace("输入幅值", magnitudes));
            }
            else
            {
                var channel = shared ? project.SharedModal!.Channels.Single(c => c.MeasurementId == d.Id) : null;
                var single = source == ExportSource.ImportedFit ? project.Fit : source == ExportSource.ImpactFit ? project.SpectralFit!.Fit : null;
                var fit = channel?.Samples ?? single?.Samples ?? project.MultiMode!.Fit.Samples;
                var residuals = channel?.Residuals ?? single?.ResidualSamples ?? project.MultiMode!.Fit.ResidualSamples;
                var measured = shared ? project.SharedModal!.Input.Channels.Single(c => c.Definition.Id == d.Id).Samples : input!.Samples.Where(s => s.FrequencyHz >= fit[0].FrequencyHz && s.FrequencyHz <= fit[^1].FrequencyHz).ToArray();
                var frequency = Array.AsReadOnly(fit.Select(r => r.FrequencyHz).ToArray());
                Chart(prefix + " / 输入与拟合", "m/N", frequency, Trace("输入幅值", measured.Select(r => (double?)r.Magnitude)), Trace("拟合幅值", fit.Select(r => (double?)r.Magnitude)));
                Chart(prefix + " / 复数残差幅值", "m/N", frequency, Trace("|输入 - 拟合|", residuals.Select(r => (double?)r.Magnitude)));
            }
            for (var i = fieldStart; i < fields.Count; i++) fields[i] = fields[i] with { MeasurementId = d.Id };
        }
        return new(project, source, projectName, projectState, version, created ?? DateTimeOffset.Now,
            fields.AsReadOnly(), warnings.Distinct().ToList().AsReadOnly(), tables.AsReadOnly(), charts.AsReadOnly(), Array.AsReadOnly(measurements));
    }
    public static string Format(object? value) => value switch { null => "不可用", double d => d.ToString("G8", CultureInfo.InvariantCulture), bool b => b ? "是" : "否", _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "未记录" };
    private static string Point(MeasurementPoint p) => $"{(p.Code.Length == 0 ? "未记录" : p.Code)}；方向 {(p.Direction == MeasurementDirection.Unknown ? "未记录" : (SharedModalInput.Sign(p.Direction) > 0 ? "+" : "-") + SharedModalInput.Axis(p.Direction))}；XYZ (m)：{(p.XMetres is null ? "未记录" : $"{Format(p.XMetres)}, {Format(p.YMetres)}, {Format(p.ZMetres)}")}";
    public static string SourceLabel(ExportSource source) => source switch { ExportSource.ImportedFrf => "当前频响曲线", ExportSource.SignalH1 => "原始 H1（加速度/力）与相干", ExportSource.ImpactH1 => "旧敲击 H1（加速度/力）", ExportSource.ImportedFit => "当前频响项单模态拟合", ExportSource.ImpactFit => "旧敲击 H1 单模态拟合", ExportSource.JointFit => "多模态联合拟合", ExportSource.SharedModes => "多测点共同模态", _ => throw new ArgumentException("未知报告来源。") };
}
