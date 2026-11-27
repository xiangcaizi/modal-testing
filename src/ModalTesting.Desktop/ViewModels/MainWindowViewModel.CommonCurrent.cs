using ModalTesting.Core.Models;
using ModalTesting.Storage.Exports;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed record CommonResultOption(CommonModalResultKind Kind, string Label);
public sealed partial class MainWindowViewModel
{
    private static readonly CommonResultOption[] CommonResultChoices = [new(CommonModalResultKind.Original, "原重构"), new(CommonModalResultKind.ComplexRefinement, "共同复数精修"), new(CommonModalResultKind.RealModal, "耦合实模态精修")];
    private int commonWorkflowStep;
    private CommonModalChannel? commonChannel;
    private CommonModalParameter? commonMode;
    private string commonCurve = "幅值";
    private bool commonCompareOriginal;
    public int CommonWorkflowStep { get => commonWorkflowStep; set { if (value is >= 0 and <= 2 && Set(ref commonWorkflowStep, value)) NotifyCommonWorkflow(); } }
    public bool ShowCommonInput => CommonWorkflowStep == 0;
    public bool ShowCommonIdentification => CommonWorkflowStep == 1;
    public bool ShowCommonResults => CommonWorkflowStep == 2;
    public bool ShowCommonCurrent => ShowCommonResults && !UseSharedLocal;
    public bool ShowCommonLocalResults => ShowCommonResults && UseSharedLocal;
    public CommonModalSnapshot? CommonCurrent { get; private set; }
    public bool HasCommonCurrent => CommonCurrent is not null;
    private bool HasMultipleCommonMethods => new object?[] { SharedModal, AdvancedSharedModal, Polyreference }.Count(r => r is not null) > 1;
    public bool CommonSelectionPending => UsePolyreference ? Polyreference?.Reconstruction is { } p && !p.Selected.Select(m => m.Key).ToHashSet().SetEquals(PolyCandidates.Where(c => c.Included).Select(c => c.Pole.Key)) :
        AdvancedSharedModal is { Scan.Selected.Count: > 0 } s && !s.Scan.Selected.Select(m => m.PoleKey).ToHashSet().SetEquals(SharedAdvancedRows.Where(c => c.Included).Select(c => c.Pole.Key));
    public string CommonSelectionNotice => CommonSelectionPending ? "模态勾选已更改；当前显示和导出仍使用上次计算结果。重新计算所选模态后再精修。" : "";
    public bool CommonHasMass => CommonCurrent?.Kind == CommonModalResultKind.RealModal;
    public IReadOnlyList<CommonModalParameter> CommonModes => CommonCurrent?.Modes ?? [];
    public IReadOnlyList<CommonModalChannel> CommonChannels => CommonCurrent?.Channels ?? [];
    public IReadOnlyList<CommonModalComponent> CommonComponents => CommonCurrent?.Components.Where(c => c.Number == CommonMode?.Number).ToArray() ?? [];
    public IReadOnlyList<CommonResultOption> CommonResults => CommonResultChoices.Where(c => c.Kind == CommonModalResultKind.Original ||
        UsePolyreference && c.Kind == CommonModalResultKind.RealModal && Polyreference?.RealModal is not null ||
        ShowSharedAdvanced && c.Kind == CommonModalResultKind.ComplexRefinement && AdvancedSharedModal?.Refinement is not null).ToArray();
    public CommonResultOption SelectedCommonResult
    {
        get => CommonResultChoices.Single(c => c.Kind == (UsePolyreference ? Polyreference?.CurrentResult : AdvancedSharedModal?.CurrentResult).GetValueOrDefault());
        set { if (value is not null && CommonResults.Contains(value)) SelectCommonResult(value.Kind); }
    }
    public bool SelectCommonResult(CommonModalResultKind kind)
    {
        if (IsBusy || !HasCommonCurrent || !CommonResults.Any(c => c.Kind == kind)) return false;
        if (SelectedCommonResult.Kind == kind) return true;
        if (UsePolyreference) Polyreference = Polyreference!.WithCurrentResult(kind);
        else AdvancedSharedModal = AdvancedSharedModal!.WithCurrentResult(kind);
        RefreshCommonCurrent(); RefreshExportState(); MarkProjectChanged(); return true;
    }
    public CommonModalChannel? CommonChannel { get => commonChannel; set { if (value is not null && CommonChannels.Contains(value) && Set(ref commonChannel, value)) { Changed(nameof(CommonChannelId)); RebuildCommonCurve(); } } }
    public Guid? CommonChannelId { get => CommonChannel?.Definition.Id; set { if (CommonChannels.FirstOrDefault(c => c.Definition.Id == value) is { } channel) CommonChannel = channel; } }
    public CommonModalParameter? CommonMode { get => commonMode; set { if (value is not null && CommonModes.Contains(value) && Set(ref commonMode, value)) { Changed(nameof(CommonModeKey)); Changed(nameof(CommonComponents)); } } }
    public string? CommonModeKey { get => CommonMode?.Key; set { if (CommonModes.FirstOrDefault(m => m.Key == value) is { } mode) CommonMode = mode; } }
    public string CommonCurve { get => commonCurve; set { if (PolyCurveChoices.Contains(value) && Set(ref commonCurve, value)) RebuildCommonCurve(); } }
    public bool CommonCompareOriginal { get => commonCompareOriginal; set { if (Set(ref commonCompareOriginal, value)) RebuildCommonCurve(); } }
    public bool CanCompareCommonOriginal => CommonCurrent is { Kind: not CommonModalResultKind.Original };
    public PlotModel? CommonFitPlot { get; private set; }
    public PlotModel? CommonResidualPlot { get; private set; }
    public string CommonCurrentSummary => CommonCurrent is not { } r ? "先在“识别与选模态”中计算所选模态。" : $"{r.Label} · {r.Modes.Count} 个模态 · {r.Channels.Count} 条频响 · {r.MinimumHz:G7}—{r.MaximumHz:G7} Hz";
    public string CommonCurrentReview => CommonCurrent?.Review ?? "";
    public string CommonComponentMeaning => CommonHasMass ? "参考分量为 +1；m、c、k 与这些参与分量配套使用。" : "正坐标下的相对复分量，参考分量归一为 1；不是质量归一化。";
    private RelayCommand? commonIdentifyCommand, commonResultsCommand, commonExportCommand, commonRefinedExportCommand, clearCommonRefinementCommand;
    public RelayCommand CommonIdentifyCommand => commonIdentifyCommand ??= new(() => CommonWorkflowStep = 1, () => true);
    public RelayCommand CommonResultsCommand => commonResultsCommand ??= new(() => CommonWorkflowStep = 2, () => true);
    public RelayCommand ExportCommonCurrentCommand => commonExportCommand ??= new(() => PrepareCommonExport(), () => !IsBusy && HasCommonCurrent);
    public RelayCommand ExportCommonRefinedCommand => commonRefinedExportCommand ??= new(() =>
    {
        if (SelectCommonResult(UsePolyreference ? CommonModalResultKind.RealModal : CommonModalResultKind.ComplexRefinement)) PrepareCommonExport();
    }, () => !IsBusy && (UsePolyreference ? Polyreference?.RealModal is not null : AdvancedSharedModal?.Refinement is not null));
    public RelayCommand ClearCommonRefinementCommand => clearCommonRefinementCommand ??= new(() =>
    {
        if (UsePolyreference && Polyreference is { } p)
        {
            Polyreference=new(p.Scan,p.Reconstruction);Changed(nameof(Polyreference));
            RefreshMatrixDynamics();RebuildPolyFit();RefreshPolyreferenceCommands();
        }
        else ClearSharedRefinementCommand.Execute(null);
        CommonWorkflowStep = 2; MarkProjectChanged(); RefreshCommonCurrent();
    }, () => !IsBusy && (UsePolyreference ? Polyreference?.RealModal is not null : AdvancedSharedModal?.Refinement is not null));
    private void NotifyCommonWorkflow()
    {
        foreach (var n in new[] { nameof(CommonWorkflowStep), nameof(ShowCommonInput), nameof(ShowCommonIdentification), nameof(ShowCommonResults), nameof(ShowCommonCurrent), nameof(ShowCommonLocalResults) }) Changed(n);
    }
    private void RefreshCommonCurrent()
    {
        CommonCurrent = UsePolyreference ? Polyreference?.Reconstruction is null ? null : CommonModalSnapshot.From(Polyreference) :
            ShowSharedAdvanced && AdvancedSharedModal?.Scan.Selected.Count > 0 ? CommonModalSnapshot.From(AdvancedSharedModal) : null;
        commonChannel = CommonChannels.FirstOrDefault(c => c.Definition.Id == commonChannel?.Definition.Id) ?? CommonChannels.FirstOrDefault();
        commonMode = CommonModes.FirstOrDefault(m => m.Key == commonMode?.Key) ?? CommonModes.FirstOrDefault();
        foreach (var n in new[] { nameof(CommonCurrent), nameof(HasCommonCurrent), nameof(CommonHasMass), nameof(CommonModes), nameof(CommonChannels), nameof(CommonComponents), nameof(CommonResults), nameof(SelectedCommonResult), nameof(CommonChannel), nameof(CommonChannelId), nameof(CommonMode), nameof(CommonModeKey), nameof(CommonCurrentSummary), nameof(CommonCurrentReview), nameof(CanCompareCommonOriginal), nameof(CommonComponentMeaning) }) Changed(n);
        RestoreCommonSearch(); NotifyCommonWorkflow(); RebuildCommonCurve(); RefreshCommonCommands();
    }
    private void RefreshCommonCommands() { commonExportCommand?.Refresh(); commonRefinedExportCommand?.Refresh(); clearCommonRefinementCommand?.Refresh(); Changed(nameof(CommonSelectionPending)); Changed(nameof(CommonSelectionNotice)); }
    private void RebuildCommonCurve()
    {
        CommonFitPlot = CommonResidualPlot = null;
        if (CommonChannel is { } channel && CommonCurrent is { } r)
        {
            CommonModalChannel? original = null;
            if (CommonCompareOriginal && CanCompareCommonOriginal)
            {
                var baseline = UsePolyreference ? CommonModalSnapshot.From(Polyreference!.WithCurrentResult(CommonModalResultKind.Original)) : CommonModalSnapshot.From(AdvancedSharedModal!.WithCurrentResult(CommonModalResultKind.Original));
                original = baseline.Channels.Single(c => c.Definition.Id == channel.Definition.Id);
            }
            PlotModel Plot(bool residual)
            {
                var plot = new PlotModel { Title = residual ? "复数残差幅值" : channel.Name + " · " + r.Label, TitleFontSize = 14, DefaultFont = "Microsoft YaHei UI", Background = OxyColors.White };
                plot.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Title = "频率 (Hz)" });
                plot.Axes.Add(new LinearAxis { Position = AxisPosition.Left, Title = residual ? "残差 (m/N)" : CommonCurve == "相位" ? "相位 (°)" : CommonCurve + " (m/N)", StringFormat = "G4" });
                plot.Legends.Add(new Legend { LegendPosition = LegendPosition.TopRight });
                void Add(string name, IEnumerable<FrfSample> samples, OxyColor color, LineStyle style)
                {
                    var series = new LineSeries { Title = name, Color = color, LineStyle = style };
                    foreach (var s in samples) series.Points.Add(new(s.FrequencyHz, residual ? s.Magnitude : ModalCurveValue(s.Value, CommonCurve)));
                    plot.Series.Add(series);
                }
                IEnumerable<FrfSample> Residual(CommonModalChannel c) => c.Input.Select((s, k) => new FrfSample(s.FrequencyHz, s.Value - c.Samples[k].Value));
                if (!residual) Add("实测", channel.Input, OxyColor.Parse("#2458A6"), LineStyle.Solid);
                Add(r.Label, residual ? Residual(channel) : channel.Samples, OxyColor.Parse("#B76816"), LineStyle.Dash);
                if (original is not null) Add("原重构", residual ? Residual(original) : original.Samples, OxyColor.Parse("#7651A6"), LineStyle.Dot);
                return plot;
            }
            CommonFitPlot = Plot(false); CommonResidualPlot = Plot(true);
        }
        Changed(nameof(CommonFitPlot)); Changed(nameof(CommonResidualPlot));
    }
    private static readonly ExportContentOption[] CommonExportContents = [new(ExportContent.CommonParameters, "共同模态参数"), new(ExportContent.CommonCurves, "实测、拟合与残差"), new(ExportContent.CommonContributions, "各频响的模态贡献"), new(ExportContent.CommonShapes, "振型／参与分量")];
    public bool IsCommonCurrentExport => exportSource?.Kind is ExportSource.AdvancedSharedModes or ExportSource.PolyreferenceModes && CommonExportContents.Any(c => c.Kind == exportContent.Kind);
    public IReadOnlyList<CommonResultOption> CommonExportResults => CommonResultChoices.Where(c => c.Kind == CommonModalResultKind.Original ||
        exportSource?.Kind == ExportSource.PolyreferenceModes && c.Kind == CommonModalResultKind.RealModal && Polyreference?.RealModal is not null ||
        exportSource?.Kind == ExportSource.AdvancedSharedModes && c.Kind == CommonModalResultKind.ComplexRefinement && AdvancedSharedModal?.Refinement is not null).ToArray();
    public CommonResultOption SelectedCommonExportResult
    {
        get => CommonResultChoices.Single(c => c.Kind == (exportSource?.Kind == ExportSource.PolyreferenceModes ? Polyreference?.CurrentResult : AdvancedSharedModal?.CurrentResult).GetValueOrDefault());
        set
        {
            if (IsBusy || !IsCommonCurrentExport || value is null || !CommonExportResults.Contains(value) || value.Kind == SelectedCommonExportResult.Kind) return;
            if (exportSource!.Kind == ExportSource.PolyreferenceModes) Polyreference = Polyreference!.WithCurrentResult(value.Kind);
            else AdvancedSharedModal = AdvancedSharedModal!.WithCurrentResult(value.Kind);
            RefreshCommonCurrent(); RefreshExportState(); MarkProjectChanged();
        }
    }
    private CommonModalSnapshot? CommonExportSnapshot => exportSource?.Kind == ExportSource.AdvancedSharedModes && AdvancedSharedModal?.Scan.Selected.Count > 0 ? CommonModalSnapshot.From(AdvancedSharedModal) :
        exportSource?.Kind == ExportSource.PolyreferenceModes && Polyreference?.Reconstruction is not null ? CommonModalSnapshot.From(Polyreference) : null;
    private string CommonExportSummary => CommonExportSnapshot is not { } r ? "尚无共同模态重构。" : $"{r.Label} · {r.Modes.Count} 个模态 · {r.Channels.Count} 条频响\n{r.MinimumHz:G7}—{r.MaximumHz:G7} Hz · {exportContent.Label} · {(EnglishDynamicsTable ? "英文列名" : "中文列名")}\n与共同模态页面的当前结果一致。";
    public bool PrepareCommonExport()
    {
        if (IsBusy || !HasCommonCurrent) return false;
        SelectedExportSource = ExportSources.Single(s => s.Kind == (UsePolyreference ? ExportSource.PolyreferenceModes : ExportSource.AdvancedSharedModes));
        ShowExportDiagnostics = false; SelectedExportContent = ExportContents.Single(c => c.Kind == ExportContent.CommonParameters); SelectedTab = 6; return true;
    }
}
