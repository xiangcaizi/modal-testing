using System.Data;
using System.Globalization;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Exports;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;
public sealed partial class MainWindowViewModel
{
    private bool matrixConditionsConfirmed;
    public bool MatrixConditionsConfirmed { get => matrixConditionsConfirmed; set { if (!IsBusy && Set(ref matrixConditionsConfirmed,value)) { CalculateCmifCommand?.Refresh(); RefreshCmifDraftState(); } } }
    public CmifResult? Cmif { get; private set; }
    public bool HasCmif => Cmif is not null;
    public bool MatrixSectionExpanded => HasCmif || UsePolyreference;
    public DataView? MatrixPreview { get; private set; }
    public string MatrixInspection { get; private set; } = "请选择频响项。";
    public PlotModel? CmifPlot { get; private set; }
    public string CmifPlotNotice { get; private set; } = "";
    private IReadOnlyList<string> CmifDraftChanges
    {
        get
        {
            if (Cmif is not { } result) return [];
            var changes = new List<string>();
            if (SharedSource.Kind != MultiModeSource.ImportedFrf) changes.Add("数据来源");
            if (!SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).ToHashSet().SetEquals(result.Input.Measurements.Select(m => m.Definition.Id))) changes.Add("勾选频响项");
            if (!double.TryParse(SharedMinimum, NumberStyles.Float, CultureInfo.InvariantCulture, out var minimum) ||
                !double.TryParse(SharedMaximum, NumberStyles.Float, CultureInfo.InvariantCulture, out var maximum) ||
                minimum != result.Input.MinimumHz || maximum != result.Input.MaximumHz) changes.Add("计算频段");
            return changes;
        }
    }
    public bool CmifNeedsRecalculation => CmifDraftChanges.Count > 0;
    public string CmifSettingsStatus => Cmif is null ? "尚未计算：请检查矩阵、确认测量条件并计算。" :
        CmifNeedsRecalculation ? "待重算：" + string.Join("、", CmifDraftChanges) + "已改变。图表、保存与导出仍使用上次计算结果。" :
        MatrixConditionsConfirmed ? "当前设置与已计算结果一致。" : "当前设置与已计算结果一致；再次计算前请重新确认测量条件。";
    private void RefreshCmifDraftState()
    {
        Changed(nameof(CmifNeedsRecalculation)); Changed(nameof(CmifSettingsStatus));
        RefreshSharedLocalInput();
        RefreshPolyreferenceCommands();
        RefreshSharedAdvancedCommands();
    }
    public string CmifSummary => Cmif is not { } r ? "尚未计算 CMIF。矩阵预览按当前勾选显示；计算使用上方频段。" :
        $"已计算：{r.Input.Layout.Rows.Count} 响应 × {r.Input.Layout.Columns.Count} 参考；{r.Input.Frequencies[0]:G8}—{r.Input.Frequencies[^1]:G8} Hz，{r.Input.Frequencies.Count} 条频率行。\n" +
        "使用正轴 SI 位移/力矩阵，无逐通道归一化；曲线为奇异值平方 σ²，序号不是模态编号。\n" +
        (Math.Min(r.Input.Layout.Rows.Count,r.Input.Layout.Columns.Count) == 1 ? "当前只有一条奇异值曲线，不能提供多分量重复模态证据。\n" : "多条曲线提供分布线索，不自动确定模态数量、阻尼或近频可分辨性。\n") +
        "图表和导出绑定上述已计算输入。零值在对数图中留空，CSV 保留数值零。";
    public RelayCommand CalculateCmifCommand { get; private set; } = null!;
    public RelayCommand ExportCmifCommand { get; private set; } = null!;
    public RelayCommand ClearCmifCommand { get; private set; } = null!;
    public RelayCommand ResetCmifZoomCommand { get; private set; } = null!;
    private void InitializeCmif()
    {
        CalculateCmifCommand = new(() => _ = CalculateCmifAsync(),() => !IsBusy && CmifInputError.Length == 0);
        ExportCmifCommand = new(() => { SelectedExportSource = ExportSources.Single(s => s.Kind == ExportSource.Cmif); SelectedTab = 6; },() => !IsBusy && HasCmif);
        ClearCmifCommand = new(() => { RestoreCmif(null); MarkProjectChanged(); },() => !IsBusy && HasCmif);
        ResetCmifZoomCommand = new(() => { CmifPlot?.ResetAllAxes(); CmifPlot?.InvalidatePlot(false); }, () => HasCmif);
        RefreshMatrixPreview();
    }
    private void RefreshMatrixPreview()
    {
        var ids = SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).ToHashSet();
        var layout = new FrfMatrixLayout(measurements.Where(m => ids.Contains(m.Definition.Id)));
        var table = new DataTable(); table.Columns.Add("Response",typeof(string)).Caption = "响应 ↓ / 激励 →";
        if (layout.Cells.Count > 0)
        {
            for (var c = 0; c < layout.Columns.Count; c++) table.Columns.Add("C"+c,typeof(string)).Caption = layout.Columns[c].Label;
            for (var r = 0; r < layout.Rows.Count; r++) table.Rows.Add(new object[] {layout.Rows[r].Label}.Concat(layout.Cells.Where(c => c.Row == r).Select(c => (object)c.Label)).ToArray());
        }
        MatrixPreview = table.DefaultView;
        MatrixInspection = $"当前勾选：{layout.Rows.Count} 响应 × {layout.Columns.Count} 参考。\n" + (layout.Issues.Count == 0 ? "组合完整；计算时继续检查频率行和范围。坐标可全部未知；相同点的坐标须一致。" : string.Join("\n",layout.Issues)) +
            (layout.Columns.Count > 1 ? "\n这是多参考输入：可计算 CMIF 或选择矩阵 pLSCF；单参考方法不接受此组合。" : "\n单参考输入也可使用 pLSCF；参考参与 MAC 只有一个分量，不能提供独立的空间判别信息。");
        Changed(nameof(MatrixPreview)); Changed(nameof(MatrixInspection));
        RefreshCmifDraftState();
        CalculateCmifCommand?.Refresh(); ExportCmifCommand?.Refresh(); ClearCmifCommand?.Refresh();
    }
    public async Task CalculateCmifAsync(CancellationToken token = default)
    {
        if (IsBusy) return;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token); sharedCancellation = cancellation;
        try
        {
            var input = CreateCommonMatrixInput(CaptureProject().Measurements);
            IsBusy = true; ErrorMessage = ""; StatusText = "正在逐频率计算 CMIF…";
            var progress = new Progress<int>(n => { if (ReferenceEquals(sharedCancellation,cancellation)) StatusText = $"CMIF：{n}/{input.Frequencies.Count} 个频率行…"; });
            var result = await Task.Run(() => CmifAnalyzer.Calculate(input,cancellation.Token,progress),cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested(); RestoreCmif(result); MarkProjectChanged();
            StatusText = "CMIF 已计算；请保存工程。曲线仅辅助判断，不是模态拟合结果。";
        }
        catch (OperationCanceledException) { StatusText = "已取消 CMIF，已有结果保留。"; }
        catch (Exception e) when (e is ArgumentException or FormatException or ArithmeticException or MathNet.Numerics.NonConvergenceException)
        { ErrorMessage = "无法计算 CMIF："+e.Message; }
        finally { sharedCancellation = null; IsBusy = false; RefreshMatrixPreview(); }
    }
    private void RestoreCmif(CmifResult? result)
    {
        Cmif = result; CmifPlot = null; CmifPlotNotice = "";
        if (result is not null)
        {
            var plot = new PlotModel { Title = "CMIF · 奇异值平方", TitleFontSize = 14, DefaultFont = "Microsoft YaHei UI", Background = OxyColors.White };
            plot.Axes.Add(new ModalPlotAxis { Position = AxisPosition.Bottom, Title = "频率 (Hz)",
                Minimum = result.Input.Frequencies[0], Maximum = result.Input.Frequencies[^1] });
            plot.Axes.Add(new LogarithmicAxis { Position = AxisPosition.Left, Title = "σ² ((m/N)²)", StringFormat = "0.##E+0" });
            plot.Legends.Add(new Legend { LegendPosition = LegendPosition.TopRight });
            for (var j = 0; j < result.SingularValues[0].Count; j++)
            {
                var series = new ViewportLineSeries { Title = "σ"+(j+1)+"²" };
                ModalResultPlots.ConfigureTracker(series, "奇异值平方", "(m/N)²");
                for (var k = 0; k < result.Input.Frequencies.Count; k++) { var s = result.SingularValues[k][j]; series.Points.Add(s > 0 && s*s > 0 ? new(result.Input.Frequencies[k],s*s) : DataPoint.Undefined); }
                plot.Series.Add(series);
            }
            CmifPlot = plot;
            if (!plot.Series.Cast<LineSeries>().Any(s => s.Points.Any(p => double.IsFinite(p.Y) && p.Y > 0)))
            {
                CmifPlotNotice = "当前计算频段没有可在对数轴显示的正值。请核对输入频响；零值仍保留在 CMIF 导出数据中。";
                plot.Axes[1].IsAxisVisible = false;
            }
        }
        foreach (var n in new[] {nameof(Cmif),nameof(HasCmif),nameof(MatrixSectionExpanded),nameof(CmifPlot),nameof(CmifSummary),nameof(CmifPlotNotice)}) Changed(n);
        ResetCmifZoomCommand?.Refresh();
        RefreshExportState(); RefreshMatrixPreview();
    }
    private void InvalidateCmifIfChanged()
    {
        if (Cmif is null || restoringProject) return;
        var current = measurements.Select(m => m.Definition.Id == CurrentMeasurement?.Id ? new Measurement(CurrentMeasurement!,CaptureMeasurementData()) : m);
        if (!Cmif.Input.Matches(current)) { RestoreCmif(null); matrixConditionsConfirmed = false; Changed(nameof(MatrixConditionsConfirmed)); }
    }
}
