using System.Globalization;
using System.Collections.ObjectModel;
using System.IO;
using ModalTesting.Core.Units;
using ModalTesting.Storage.Exports;

namespace ModalTesting.Desktop.ViewModels;

public sealed record ExportSourceOption(ExportSource Kind, string Label);
public sealed record ExportContentOption(ExportContent Kind, string Label);
public sealed record ExportFormatOption(ExportFormat Kind, string Label);

public sealed partial class MainWindowViewModel
{
    private static readonly ExportSourceOption[] AllExportSources = [new(ExportSource.ImportedFrf, "当前频响曲线"), new(ExportSource.SignalH1, "原始 H1（加速度/力）与相干"), new(ExportSource.ImpactH1, "旧敲击 H1（加速度/力）"),
        new(ExportSource.ImportedFit, "当前频响项单模态拟合"), new(ExportSource.ImpactFit, "旧敲击 H1 的单模态拟合"), new(ExportSource.JointFit, "多模态联合拟合"), new(ExportSource.SharedModes, "多测点共同模态"), new(ExportSource.AdvancedModes, "高级识别 · 当前算法"), new(ExportSource.AdvancedSharedModes, "多响应共享极点 LSCF"), new(ExportSource.Cmif, "CMIF · 频响矩阵"), new(ExportSource.PolyreferenceModes, "矩阵 pLSCF · 多参考"), new(ExportSource.MatrixDynamics,"耦合实模态 · 动力学模型")];
    private static readonly ExportContentOption[] AllExportContents = [new(ExportContent.Curve, "复数曲线"), new(ExportContent.Comparison, "输入、拟合与残差比较"),
        new(ExportContent.Parameters, "模态参数"), new(ExportContent.Stability, "稳定性检查摘要"), new(ExportContent.Shapes, "各测点相对振型"), new(ExportContent.ModePairs, "已选模态可分辨性"),
        new(ExportContent.RefinementParameters, "精修前后参数"), new(ExportContent.RefinementComparison, "精修曲线与权重")];
    private static readonly ExportFormatOption[] AllExportFormats = [new(ExportFormat.Csv, "CSV 表格"), new(ExportFormat.Frf, "FRF 曲线文件")];
    private ExportSourceOption? exportSource;
    private ExportContentOption exportContent = AllExportContents[0];
    private ExportFormatOption exportFormat = AllExportFormats[0];
    private FrfUnit exportUnit = FrfUnit.MetresPerNewton;
    private string exportMinimum = "", exportMaximum = "";
    private object? exportIdentity;
    private CancellationTokenSource? exportCancellation;
    public IReadOnlyList<ExportSourceOption> ExportSources { get; private set; } = [];
    public IReadOnlyList<ExportContentOption> ExportContents { get; private set; } = [AllExportContents[0]];
    public IReadOnlyList<ExportFormatOption> ExportFormats { get; private set; } = AllExportFormats;
    public ObservableCollection<FrfUnit> ExportUnits { get; } = [FrfUnit.MetresPerNewton];
    public ExportSourceOption? SelectedExportSource { get => exportSource; set { if (!IsBusy && value is not null && ExportSources.Contains(value) && Set(ref exportSource, value)) RefreshExportState(preserveContent: false); } }
    public ExportContentOption SelectedExportContent { get => exportContent; set { if (!IsBusy && value is not null && ExportContents.Contains(value) && Set(ref exportContent, value)) RefreshExportState(); } }
    public ExportContent SelectedExportContentKind
    {
        get => exportContent.Kind;
        set { if (ExportContents.FirstOrDefault(c => c.Kind == value) is { } option) SelectedExportContent = option; }
    }
    public ExportFormatOption SelectedExportFormat { get => exportFormat; set { if (!IsBusy && value is not null && ExportFormats.Contains(value) && Set(ref exportFormat, value)) RefreshExportState(); } }
    public FrfUnit SelectedExportUnit { get => exportUnit; set { if (!IsBusy && value is not null && ExportUnits.Contains(value) && Set(ref exportUnit, value)) { Changed(nameof(SelectedExportUnitSymbol)); Changed(nameof(ExportSummary)); } } }
    public string? SelectedExportUnitSymbol
    {
        get => exportUnit.Symbol;
        set { if (ExportUnits.FirstOrDefault(u => u.Symbol == value) is { } unit) SelectedExportUnit = unit; }
    }
    public string ExportMinimum { get => exportMinimum; set { if (!IsBusy && CanEditExportRange && Set(ref exportMinimum, value)) RefreshExportValidation(); } }
    public string ExportMaximum { get => exportMaximum; set { if (!IsBusy && CanEditExportRange && Set(ref exportMaximum, value)) RefreshExportValidation(); } }
    public string ExportSelectionError { get; private set; } = "";
    public bool SupportsExportReport => exportSource is not null && exportSource.Kind is not (ExportSource.AdvancedModes or ExportSource.AdvancedSharedModes or ExportSource.Cmif or ExportSource.PolyreferenceModes or ExportSource.MatrixDynamics);
    // Reports use the complete committed input; the editable CSV/FRF range does not crop them.
    public bool CanGenerateReport => !IsBusy && SupportsExportReport;
    public string ReportAvailability => IsMatrixDynamicsExport ? "耦合动力学可导出参数及频响 CSV；尚不提供 PDF 报告。" : exportSource?.Kind == ExportSource.Cmif ? "CMIF 可导出奇异值、平方及矩阵来源 CSV；尚不提供 PDF 报告。" : exportSource?.Kind is ExportSource.AdvancedModes or ExportSource.AdvancedSharedModes or ExportSource.Cmif or ExportSource.PolyreferenceModes ? "高级识别支持下方 CSV 导出：扫描、参数、复数重构与残差；共享结果还可导出相对复分量。PDF 报告暂未接入此来源。" : "报告包含来源、参数、质量提示及图表，可预览并导出 PDF、PNG 或图表包。";
    public bool CanExport => !IsBusy && exportSource is not null && ExportSelectionError.Length == 0;
    public bool CanEditExportRange => exportSource?.Kind is ExportSource.ImportedFrf or ExportSource.ImpactH1 or ExportSource.SignalH1;
    public bool CanChooseExportUnit => exportSource?.Kind is not (ExportSource.SharedModes or ExportSource.AdvancedModes or ExportSource.AdvancedSharedModes or ExportSource.Cmif or ExportSource.PolyreferenceModes or ExportSource.MatrixDynamics) && exportContent.Kind is ExportContent.Curve or ExportContent.Comparison;
    public string ExportExtension => exportFormat.Kind switch { ExportFormat.Frf => ".frf", ExportFormat.Zip => ".zip", _ => ".csv" };
    public string SuggestedExportName => IsMatrixDynamicsExport ? $"coupled-dynamics-{exportContent.Kind}{ExportExtension}" : IsDynamicsExport ? $"modal-{CurrentMeasurement?.Id.ToString("N")[..8]}-{dynamicsResult.Kind}-{exportContent.Kind}{ExportExtension}" : exportSource?.Kind == ExportSource.SharedModes ? $"shared-modal-{exportContent.Kind}{ExportExtension}" : $"modal-{CurrentMeasurement?.Id.ToString("N")[..8]}-{exportSource?.Kind}-{exportContent.Kind}{ExportExtension}";
    public string ExportSummary => IsCommonCurrentExport ? CommonExportSummary : IsMatrixDynamicsExport ? MatrixDynamicsExportSummary : exportSource is null ? "尚无可导出的数据。请导入 FRF，或完成频响/拟合计算。" :
        IsDynamicsExport ? DynamicsExportSummary : $"{(exportSource.Kind == ExportSource.PolyreferenceModes ? PolySummary : exportSource.Kind == ExportSource.Cmif ? CmifSummary : exportSource.Kind == ExportSource.AdvancedSharedModes ? SharedAdvancedSummary : exportSource.Kind == ExportSource.SharedModes ? SharedSummary : MeasurementSummary)}\n{exportSource.Label} · {exportContent.Label} · {(CanChooseExportUnit ? exportUnit.Symbol : "参数按 SI、百分数及列名单位输出")}\n" +
        (exportSource.Kind is ExportSource.ImportedFrf or ExportSource.SignalH1 ? CurrentFrfOrigin + "\n" : "") +
        (exportSource.Kind == ExportSource.AdvancedSharedModes && AdvancedSharedModal?.Refinement is not null ? "已有独立精修结果：请选择“精修前后参数”或“精修曲线与权重”；其余内容仍对应原扫描及重构。\n" : "") +
        (CanEditExportRange ? "默认完整输入；可填写导出频段，图表缩放不会裁剪导出数据。" : "使用当前结果已提交的完整计算频段，未提交的分析文字不影响导出。") + "\n" +
        (exportFormat.Kind == ExportFormat.Frf ? "FRF 仅含复数曲线及单位。来源、质量提示、参数和检查详情请使用 CSV 或工程文件。" : "CSV 保留来源和质量提示；无效 H1、不可用相干及零幅值相位留空，不补零。");
    private object? ExportIdentity(ExportSource kind) => kind switch
    { ExportSource.ImportedFrf => Data, ExportSource.SignalH1 => CurrentSignalTransfer, ExportSource.ImpactH1 => spectra, ExportSource.ImportedFit => FitResult, ExportSource.ImpactFit => SpectralFit, ExportSource.SharedModes => SharedModal, ExportSource.AdvancedModes => AdvancedModal, ExportSource.AdvancedSharedModes => AdvancedSharedModal, ExportSource.Cmif => Cmif, ExportSource.PolyreferenceModes => Polyreference, ExportSource.MatrixDynamics => MatrixDynamics, _ => MultiMode };
    private void RefreshExportState(bool preserveContent = true)
    {
        ExportSources = AllExportSources.Where(s => ExportIdentity(s.Kind) is not null).ToArray();
        if (exportSource is null || !ExportSources.Contains(exportSource)) exportSource = ExportSources.FirstOrDefault();
        var raw = exportSource?.Kind is ExportSource.ImportedFrf or ExportSource.ImpactH1 or ExportSource.SignalH1;
        ExportContents = exportSource?.Kind == ExportSource.PolyreferenceModes ? AllExportContents.Where(c => c.Kind == ExportContent.Stability || Polyreference!.Reconstruction is not null && c.Kind is ExportContent.Parameters or ExportContent.Comparison or ExportContent.Shapes).ToArray() : exportSource?.Kind == ExportSource.Cmif ? [new(ExportContent.Curve,"CMIF 奇异值及平方")] : exportSource?.Kind == ExportSource.AdvancedSharedModes ? AllExportContents.Where(c=>c.Kind==ExportContent.Stability || AdvancedSharedModal!.Scan.Selected.Count>0 && c.Kind is ExportContent.Parameters or ExportContent.Comparison or ExportContent.Shapes || AdvancedSharedModal!.Scan.Selected.Count>1 && c.Kind==ExportContent.ModePairs).ToArray() : exportSource?.Kind == ExportSource.AdvancedModes ? AllExportContents.Where(c => c.Kind == ExportContent.Stability || AdvancedModal!.Selected.Count > 0 && c.Kind is ExportContent.Parameters or ExportContent.Comparison).ToArray() : exportSource?.Kind == ExportSource.SharedModes ? AllExportContents.Where(c => c.Kind is ExportContent.Parameters or ExportContent.Shapes or ExportContent.Comparison).ToArray() : raw || exportSource is null ? [AllExportContents[0]] : AllExportContents.Where(c => c.Kind is not (ExportContent.Shapes or ExportContent.ModePairs) && (c.Kind != ExportContent.Stability || exportSource.Kind == ExportSource.JointFit && MultiMode?.Assessment is not null)).ToArray();
        ExportContents = ExportContents.Where(c => c.Kind is not (ExportContent.RefinementParameters or ExportContent.RefinementComparison)).ToArray();
        if (exportSource?.Kind == ExportSource.AdvancedSharedModes && AdvancedSharedModal?.Refinement is not null || exportSource?.Kind == ExportSource.AdvancedModes && AdvancedModal?.Refinement is not null)
            ExportContents = [..ExportContents, ..AllExportContents.Where(c => c.Kind is ExportContent.RefinementParameters or ExportContent.RefinementComparison)];
        if (exportSource?.Kind == ExportSource.AdvancedModes) ExportContents = ExportContents.Select(c => c.Kind switch { ExportContent.Parameters => new ExportContentOption(c.Kind,"原扫描极点参数"), ExportContent.Comparison => new ExportContentOption(c.Kind,"原重构与残差"), _ => c }).ToArray();
        if (exportSource?.Kind == ExportSource.AdvancedModes && AdvancedModal is { } advanced)
        {
            if (advanced.Selected.Count > 0) ExportContents = [new(ExportContent.CurrentParameters, "当前采用的模态参数"), ..ExportContents];
            var state = advanced.RefinementAdopted ? "（已采用）" : "（未采用，仅供复核）";
            ExportContents = ExportContents.Select(c => c.Kind is ExportContent.RefinementParameters or ExportContent.RefinementComparison ? new ExportContentOption(c.Kind, c.Label + state) : c).ToArray();
            if (advanced.Selected.Count > 0) ExportContents = showExportDiagnostics ? [..DynamicsContents, ..ExportContents] : DynamicsContents;
            if (!ReferenceEquals(advanced, exportIdentity))
            {
                dynamicsResult = ResultOption(advanced.CurrentResult);
                if (!preserveContent || !ExportContents.Any(c => c.Kind == exportContent.Kind))
                    exportContent = ExportContents.Single(c => c.Kind == (advanced.Selected.Count == 0 ? ExportContent.Stability : ExportContent.DynamicsParameters));
            }
        }
        if (IsMatrixDynamicsExport) ExportContents = DynamicsContents;
        if (exportSource?.Kind is ExportSource.AdvancedSharedModes or ExportSource.PolyreferenceModes && CommonExportSnapshot is not null)
            ExportContents = ShowExportDiagnostics ? [..CommonExportContents, ..ExportContents] : CommonExportContents;
        if (!ExportContents.Contains(exportContent)) exportContent = ExportContents.FirstOrDefault(c => c.Kind == exportContent.Kind) ?? ExportContents[0];
        ExportFormats = exportContent.Kind == ExportContent.DynamicsPackage ? [new(ExportFormat.Zip, "ZIP 模型包")] : exportContent.Kind == ExportContent.Curve && exportSource?.Kind != ExportSource.Cmif ? AllExportFormats : [AllExportFormats[0]];
        if (!ExportFormats.Contains(exportFormat)) exportFormat = ExportFormats[0];
        var quantity = exportSource?.Kind switch { ExportSource.ImportedFrf => Data!.SourceUnit.Quantity, ExportSource.ImpactH1 or ExportSource.SignalH1 => FrfQuantity.AccelerationPerForce, _ => FrfQuantity.DisplacementPerForce };
        var units = FrfUnit.All.Where(u => u.Quantity == quantity).ToArray();
        foreach (var obsolete in ExportUnits.Where(u => !units.Contains(u)).ToArray()) ExportUnits.Remove(obsolete);
        foreach (var unit in units) if (!ExportUnits.Contains(unit)) ExportUnits.Add(unit);
        if (!ExportUnits.Contains(exportUnit) || !CanChooseExportUnit) exportUnit = ExportUnits.First(u => u.ScaleToSi == 1);
        var identity = exportSource is null ? null : ExportIdentity(exportSource.Kind);
        if (!ReferenceEquals(identity, exportIdentity))
        {
            exportIdentity = identity;
            var low = exportSource?.Kind switch { ExportSource.ImportedFrf => Data!.MinimumFrequencyHz, ExportSource.ImpactH1 => spectra!.Bins[0].FrequencyHz, ExportSource.SignalH1 => CurrentSignalTransfer!.Spectrum.Bins[0].FrequencyHz,
                ExportSource.ImportedFit => FitResult!.MinimumFrequencyHz, ExportSource.ImpactFit => SpectralFit!.Fit.MinimumFrequencyHz, ExportSource.JointFit => MultiMode!.Fit.MinimumFrequencyHz, ExportSource.SharedModes => SharedModal!.Input.MinimumHz, ExportSource.AdvancedModes => AdvancedModal!.Options.MinimumHz, ExportSource.AdvancedSharedModes => AdvancedSharedModal!.Input.Options.MinimumHz, _ => (double?)null };
            var high = exportSource?.Kind switch { ExportSource.ImportedFrf => Data!.MaximumFrequencyHz, ExportSource.ImpactH1 => spectra!.Bins[^1].FrequencyHz, ExportSource.SignalH1 => CurrentSignalTransfer!.Spectrum.Bins[^1].FrequencyHz,
                ExportSource.ImportedFit => FitResult!.MaximumFrequencyHz, ExportSource.ImpactFit => SpectralFit!.Fit.MaximumFrequencyHz, ExportSource.JointFit => MultiMode!.Fit.MaximumFrequencyHz, ExportSource.SharedModes => SharedModal!.Input.MaximumHz, ExportSource.AdvancedModes => AdvancedModal!.Options.MaximumHz, ExportSource.AdvancedSharedModes => AdvancedSharedModal!.Input.Options.MaximumHz, _ => (double?)null };
            exportMinimum = low?.ToString("G17", CultureInfo.InvariantCulture) ?? ""; exportMaximum = high?.ToString("G17", CultureInfo.InvariantCulture) ?? "";
        }
        RefreshExportValidation();
        foreach (var name in new[] { nameof(ExportSources), nameof(ExportContents), nameof(ExportFormats), nameof(ExportUnits), nameof(SelectedExportSource), nameof(SelectedExportContent), nameof(SelectedExportFormat),
            nameof(SelectedExportContentKind), nameof(SelectedExportUnit), nameof(SelectedExportUnitSymbol), nameof(ExportMinimum), nameof(ExportMaximum), nameof(SupportsExportReport), nameof(ReportAvailability), nameof(CanEditExportRange), nameof(CanChooseExportUnit), nameof(ExportSummary) }) Changed(name);
        NotifyDynamicsExport();
    }
    private void RefreshExportValidation()
    {
        ExportSelectionError = GetExportSelectionError();
        Changed(nameof(ExportSelectionError)); Changed(nameof(CanExport)); Changed(nameof(CanGenerateReport));
    }
    private string GetExportSelectionError()
    {
        if (!CanEditExportRange) return "";
        if (!double.TryParse(exportMinimum, NumberStyles.Float, CultureInfo.InvariantCulture, out var low) ||
            !double.TryParse(exportMaximum, NumberStyles.Float, CultureInfo.InvariantCulture, out var high)) return "请输入有效的导出起止频率。";
        var inputLow = exportSource!.Kind switch { ExportSource.ImportedFrf => Data!.MinimumFrequencyHz,
            ExportSource.ImpactH1 => spectra!.Bins[0].FrequencyHz, _ => CurrentSignalTransfer!.Spectrum.Bins[0].FrequencyHz };
        var inputHigh = exportSource.Kind switch { ExportSource.ImportedFrf => Data!.MaximumFrequencyHz,
            ExportSource.ImpactH1 => spectra!.Bins[^1].FrequencyHz, _ => CurrentSignalTransfer!.Spectrum.Bins[^1].FrequencyHz };
        if (CurveExportValidation.RangeError(low, high, inputLow, inputHigh) is { } error) return error;
        // Validate existing samples without capturing the project or constructing export rows on each keystroke.
        IEnumerable<(double Frequency, bool Missing)> points = exportSource.Kind switch
        {
            ExportSource.ImportedFrf => Data!.Samples.Select(s => (s.FrequencyHz, false)),
            ExportSource.ImpactH1 => spectra!.Bins.Select(b => (b.FrequencyHz, b.H1 is null)),
            _ => CurrentSignalTransfer!.Spectrum.Bins.Select(b => (b.FrequencyHz, b.H1 is null))
        };
        var count = 0; var hasMissing = false;
        foreach (var point in points)
            if (point.Frequency >= low && point.Frequency <= high) { count++; hasMissing |= point.Missing; }
        return CurveExportValidation.SelectionError(count, hasMissing, exportFormat.Kind == ExportFormat.Frf) ?? "";
    }
    private ResultExport CreateSelectedExport()
    {
        if (exportSource is null) throw new ArgumentException("没有可导出的数据。");
        double? low = null, high = null;
        if (CanEditExportRange)
        {
            if (!double.TryParse(exportMinimum, NumberStyles.Float, CultureInfo.InvariantCulture, out var minimum) ||
                !double.TryParse(exportMaximum, NumberStyles.Float, CultureInfo.InvariantCulture, out var maximum)) throw new ArgumentException("请输入有效的导出起止频率。");
            low = minimum; high = maximum;
        }
        return ResultExport.Prepare(CaptureProject(), new(exportSource.Kind, exportContent.Kind, exportFormat.Kind, CanChooseExportUnit ? exportUnit : null, low, high,
            IsDynamicsExport ? dynamicsResult.Kind : DynamicsResultSelection.Original,
            (IsDynamicsExport || IsMatrixDynamicsExport || IsCommonCurrentExport) && !EnglishDynamicsTable ? DynamicsTableLanguage.Chinese : DynamicsTableLanguage.English));
    }
    public bool ValidateExportSelection()
    {
        if (!CanExport) return false;
        try { _ = CreateSelectedExport(); ErrorMessage = ""; return true; }
        catch (ArgumentException error) { ErrorMessage = "无法导出：" + error.Message; return false; }
    }
    public bool PrepareCurrentModalParameterExport()
    {
        if (IsBusy || !HasAdvancedReconstruction) return false;
        SelectedExportSource = ExportSources.Single(s => s.Kind == ExportSource.AdvancedModes);
        ShowExportDiagnostics = false;
        SelectedExportContent = ExportContents.Single(c => c.Kind == ExportContent.DynamicsParameters);
        SelectedDynamicsResult = ResultOption(AdvancedModal!.CurrentResult);
        return ValidateExportSelection();
    }
    public Task<bool> ExportCurrentModalParametersAsync(string path, bool overwrite = false, CancellationToken token = default) =>
        PrepareCurrentModalParameterExport() ? ExportResultsAsync(path, overwrite, token) : Task.FromResult(false);
    public async Task<bool> ExportResultsAsync(string path, bool overwrite = false, CancellationToken token = default)
    {
        if (IsBusy) return false;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        exportCancellation = cancellation; IsBusy = true; ErrorMessage = ""; StatusText = "正在导出当前结果…";
        try
        {
            cancellation.Token.ThrowIfCancellationRequested(); var export = CreateSelectedExport();
            await new ResultExportWriter().WriteFileAsync(path, export, overwrite, cancellation.Token);
            StatusText = $"已导出 {Path.GetFileName(path)}。{export.Description}。工程保存状态不变。"; return true;
        }
        catch (OperationCanceledException) { StatusText = "已取消导出，已有目标文件保持不变。"; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { ErrorMessage = "无法导出：" + error.Message; StatusText = "导出未完成，工程和已有目标文件保持不变。"; }
        finally { exportCancellation = null; IsBusy = false; }
        return false;
    }
    public void CancelExport() => exportCancellation?.Cancel();
}
