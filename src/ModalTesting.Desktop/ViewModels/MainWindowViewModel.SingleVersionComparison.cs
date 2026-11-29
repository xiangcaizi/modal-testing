using System.IO;
using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Storage.Exports;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;
public sealed partial class MainWindowViewModel
{
    private ModalAnalysisVersion? plottedVersionA, plottedVersionB;
    private string versionCurve = "幅值", versionPlotKind = "重构";
    private bool versionChangesOnly = true;
    private IReadOnlyList<VersionCandidateChange> versionCandidateChanges = [];
    private VersionCandidateChange? versionCandidateSelection;
    public string[] VersionCurveKinds { get; } = ["幅值", "相位", "实部", "虚部"];
    public string[] VersionPlotKinds { get; } = ["重构", "残差幅值"];
    public string VersionCurve { get => versionCurve; set { if (!IsBusy && VersionCurveKinds.Contains(value) && Set(ref versionCurve, value)) RebuildVersionPlots(); } }
    public string VersionPlotKind { get => versionPlotKind; set { if (!IsBusy && VersionPlotKinds.Contains(value) && Set(ref versionPlotKind, value)) Changed(nameof(VersionPlot)); } }
    public bool VersionChangesOnly { get => versionChangesOnly; set { if (!IsBusy && Set(ref versionChangesOnly, value)) RefreshVersionCandidateRows(); } }
    public IReadOnlyList<VersionCandidateChange> VersionCandidateRows => versionChangesOnly ? versionCandidateChanges.Where(r => r.Changed).ToArray() : versionCandidateChanges;
    public VersionCandidateChange? VersionCandidateSelection
    {
        get => versionCandidateSelection;
        set { if (!IsBusy && (value is null || VersionCandidateRows.Contains(value)) && Set(ref versionCandidateSelection, value)) Changed(nameof(VersionCandidateDetail)); }
    }
    public string VersionCandidateDetail => versionCandidateSelection is not { } r ? "选择一行查看两侧完整判断理由；无变化时可取消“仅看变化”。" :
        $"{r.Key} · {r.FrequencyHz:G8} Hz · 阶次 {r.Order}\nA：{r.StatusA} · {(r.SelectedA ? "已提交重构" : "未提交重构")}\n{r.ReasonA}\nB：{r.StatusB} · {(r.SelectedB ? "已提交重构" : "未提交重构")}\n{r.ReasonB}";
    private ModalVersionComparison? CurrentVersionComparison => versionA is not null && versionB is not null ? new(versionA, versionB) : null;
    public bool HasSingleVersionPair => versionA?.IsSingle == true && versionB?.IsSingle == true;
    public bool HasVersionCurves => CurrentVersionComparison?.SingleCurvesAvailable == true;
    public bool CanCompareSingleCurves => !IsBusy && CurrentVersionComparison?.SingleCurvesAvailable == true;
    public bool CanCompareSingleCandidates => !IsBusy && CurrentVersionComparison?.CandidateChangesAvailable == true;
    public string VersionCurveStatus => CurrentVersionComparison?.SingleCurveStatus ?? "选择两个单响应版本。";
    public string VersionCandidateStatus => CurrentVersionComparison is not { } c ? "选择两个单响应版本。" :
        c.CandidateComparisonStatus + (c.CandidateChangesAvailable ? $"\nA：{SingleVersionPolicy(c.A)}；B：{SingleVersionPolicy(c.B)}。\n{versionCandidateChanges.Count(r => r.StatusChanged)} 个候选推荐状态变化，{versionCandidateChanges.Count(r => r.SelectionChanged)} 个候选提交选择变化（逐阶候选计数，不是物理模态数）。" : "");
    public PlotModel? VersionReconstructionPlot { get; private set; }
    public PlotModel? VersionResidualPlot { get; private set; }
    public PlotModel? VersionPlot => versionPlotKind == "重构" ? VersionReconstructionPlot : VersionResidualPlot;
    private static string SingleVersionPolicy(ModalAnalysisVersion v) => v.Single?.CandidateReview is not { } r ? "旧扫描规则" : CandidatePolicyNames.Applied(r.Data.Options.NoiseAssumptionsConfirmed) + (r.Data.Options.NoiseAssumptionsConfirmed ? "（已确认条件）" : "");
    private ModalAnalysisVersion? versionExportOwner;
    private ExportContent versionExportContent = ExportContent.Stability;
    public ExportContent VersionExportContent
    {
        get => versionExportContent;
        set { if (!IsBusy && VersionExportContents.Any(c => c.Kind == value)) Set(ref versionExportContent, value); }
    }
    public IReadOnlyList<ExportContentOption> VersionExportContents
    {
        get
        {
            if (versionA is null) return [];
            List<ExportContentOption> values = [new(ExportContent.Stability, "A：完整扫描与依据")];
            if (versionA.Modes.Count > 0)
            {
                values.Add(new(ExportContent.Parameters, "A：原扫描参数")); values.Add(new(ExportContent.Comparison, "A：原重构对比"));
                if (!versionA.IsSingle) values.Add(new(ExportContent.Shapes, "A：原相对复分量"));
            }
            if (versionA.Single?.Refinement is not null || versionA.Snapshot.AdvancedSharedModal?.Refinement is not null)
            {
                var state = versionA.Single is { } single ? (single.RefinementAdopted ? "（已采用）" : "（未采用）") : "";
                values.Add(new(ExportContent.RefinementParameters, "A：精修参数" + state)); values.Add(new(ExportContent.RefinementComparison, "A：精修曲线" + state));
            }
            if (versionA.Single is { Selected.Count: > 0 } r)
            {
                values.Insert(0,new(ExportContent.DynamicsComparison,"A：当前实测、拟合与残差 · "+r.ResultOrigin));
                values.Insert(0,new(ExportContent.DynamicsParameters,"A：当前模态参数 · "+r.ResultOrigin));
            }
            else if(versionA.CommonResult is { } common)
                values.InsertRange(0,CommonExportContents.Select(c=>new ExportContentOption(c.Kind,"A："+c.Label+" · "+common.Label)));
            return values;
        }
    }
    private void RefreshSingleVersionComparison()
    {
        Changed(nameof(VersionInputComparison));
        // Unrelated command/busy refreshes must not discard the user's zoom or focused row.
        if (!ReferenceEquals(plottedVersionA, versionA) || !ReferenceEquals(plottedVersionB, versionB))
        {
            plottedVersionA = versionA; plottedVersionB = versionB;
            var c = CurrentVersionComparison;
            versionCandidateChanges = c?.CandidateChangesAvailable == true ? c.CandidateChanges() : [];
            RefreshVersionCandidateRows(); RebuildVersionPlots();
        }
        foreach (var name in new[] { nameof(HasSingleVersionPair), nameof(HasVersionCurves), nameof(CanCompareSingleCurves), nameof(CanCompareSingleCandidates), nameof(VersionCurveStatus), nameof(VersionCandidateStatus) }) Changed(name);
    }
    private void RefreshVersionCandidateRows()
    {
        versionCandidateSelection = VersionCandidateRows.FirstOrDefault(r => r.Key == versionCandidateSelection?.Key) ?? VersionCandidateRows.FirstOrDefault();
        Changed(nameof(VersionCandidateRows)); Changed(nameof(VersionCandidateSelection)); Changed(nameof(VersionCandidateDetail));
        RefreshVersionDisplayRows();
    }
    private void RebuildVersionPlots()
    {
        VersionReconstructionPlot = VersionResidualPlot = null;
        if (CurrentVersionComparison is { SingleCurvesAvailable: true } c)
        {
            var rows = c.SingleCurves();
            PlotModel Plot(string title, string unit)
            {
                var plot = new PlotModel { Title = title, TitleFontSize = 13, DefaultFont = "Microsoft YaHei UI", DefaultFontSize = 11, Background = OxyColors.White };
                plot.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Title = "频率 (Hz)", Minimum = rows[0].FrequencyHz, Maximum = rows[^1].FrequencyHz });
                plot.Axes.Add(new LinearAxis { Position = AxisPosition.Left, Title = unit, StringFormat = "G3" });
                plot.Legends.Add(new Legend { LegendPosition = LegendPosition.TopCenter, LegendPlacement = LegendPlacement.Outside, LegendOrientation = LegendOrientation.Horizontal, LegendFontSize = 10 });
                return plot;
            }
            VersionReconstructionPlot = Plot("版本重构 · " + VersionCurve, VersionCurve == "相位" ? "相位 (°)" : "m/N");
            VersionResidualPlot = Plot("版本残差幅值 · |输入−重构|", "m/N");
            double Component(Complex v) => ModalResultPlots.Component(v, VersionCurve);
            void Add(PlotModel plot, string title, string color, LineStyle style, Func<VersionCurveSample, double?> value)
            {
                var series = new LineSeries { Title = title, Color = OxyColor.Parse(color), LineStyle = style, StrokeThickness = 1.6 };
                ModalResultPlots.ConfigureTracker(series, ReferenceEquals(plot, VersionResidualPlot) ? "残差幅值" : VersionCurve);
                foreach (var r in rows) series.Points.Add(value(r) is { } y && double.IsFinite(y) ? new(r.FrequencyHz, y) : DataPoint.Undefined);
                plot.Series.Add(series);
            }
            Add(VersionReconstructionPlot, "输入", "#737C89", LineStyle.Dot, r => Component(r.Input));
            Add(VersionReconstructionPlot, "A", "#2458A6", LineStyle.Solid, r => r.A is { } a ? Component(a) : null);
            Add(VersionReconstructionPlot, "B", "#B76816", LineStyle.Dash, r => r.B is { } b ? Component(b) : null);
            Add(VersionResidualPlot, "A", "#2458A6", LineStyle.Solid, r => r.A is { } a ? (r.Input - a).Magnitude : null);
            Add(VersionResidualPlot, "B", "#B76816", LineStyle.Dash, r => r.B is { } b ? (r.Input - b).Magnitude : null);
        }
        Changed(nameof(VersionReconstructionPlot)); Changed(nameof(VersionResidualPlot)); Changed(nameof(VersionPlot));
    }
    public void ResetVersionZoom() { VersionPlot?.ResetAllAxes(); VersionPlot?.InvalidatePlot(false); }
    public PlotModel CreateVersionPlotSnapshot()
    {
        var source = VersionPlot ?? throw new ArgumentException("当前没有可用的版本对照曲线。");
        var copy = new PlotModel { Title = source.Title, TitleFontSize = 14, DefaultFont = source.DefaultFont, Background = OxyColors.White };
        foreach (var axis in source.Axes) copy.Axes.Add(new LinearAxis { Position = axis.Position, Title = axis.Title, StringFormat = axis.StringFormat,
            Minimum = double.IsFinite(axis.ActualMinimum) ? axis.ActualMinimum : axis.Minimum, Maximum = double.IsFinite(axis.ActualMaximum) ? axis.ActualMaximum : axis.Maximum });
        copy.Legends.Add(new Legend { LegendPosition = LegendPosition.TopCenter, LegendPlacement = LegendPlacement.Outside, LegendOrientation = LegendOrientation.Horizontal });
        foreach (var series in source.Series.OfType<LineSeries>())
        { var line = new LineSeries { Title = series.Title, Color = series.Color, LineStyle = series.LineStyle, StrokeThickness = series.StrokeThickness,
            CanTrackerInterpolatePoints = series.CanTrackerInterpolatePoints, TrackerFormatString = series.TrackerFormatString }; line.Points.AddRange(series.Points); copy.Series.Add(line); }
        return copy;
    }
    public async Task<bool> ExportSingleVersionComparisonAsync(string path, bool candidates, bool overwrite = false)
    {
        if (IsBusy || CurrentVersionComparison is not { } c) return false;
        try
        {
            var export = candidates ? ResultExport.PrepareSingleVersionCandidates(c) : ResultExport.PrepareSingleVersionCurves(c);
            IsBusy = true; await new ResultExportWriter().WriteFileAsync(path, export, overwrite);
            ErrorMessage = ""; StatusText = "已导出单响应历史对照 CSV；候选表包含全部候选及变化标志。"; return true;
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { ErrorMessage = "版本导出失败：" + e.Message; return false; }
        finally { IsBusy = false; }
    }
}
