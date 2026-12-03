using ModalTesting.Core.Models;
using ModalTesting.Storage.Exports;
using OxyPlot;

namespace ModalTesting.Desktop.ViewModels;

public sealed record CommonResultOption(CommonModalResultKind Kind, string Label);
public sealed partial class MainWindowViewModel
{
    private static readonly CommonResultOption[] CommonResultChoices = [new(CommonModalResultKind.Original, "原重构"), new(CommonModalResultKind.ComplexRefinement, "共同复数精修"), new(CommonModalResultKind.RealModal, "耦合实模态精修")];
    private int commonWorkflowStep;
    private CommonModalChannel? commonChannel;
    private CommonModalParameter? commonMode;
    private readonly ModalModeFocus commonModeFocus = new();
    private string commonCurve = "幅值";
    private bool commonCompareOriginal;
    public int CommonWorkflowStep { get => commonWorkflowStep; set { if (value is >= 0 and <= 2 && Set(ref commonWorkflowStep, value)) NotifyCommonWorkflow(); } }
    public bool ShowCommonInput => CommonWorkflowStep == 0;
    public bool ShowCommonIdentification => CommonWorkflowStep == 1;
    public bool ShowCommonResults => CommonWorkflowStep == 2;
    public bool ShowCommonCurrent => ShowCommonResults && !UseSharedLocal;
    public bool ShowCommonLocalResults => ShowCommonResults && UseSharedLocal;
    public string CommonResultStepLabel => UseSharedLocal ? "结果" : "结果与精修";
    public CommonModalSnapshot? CommonCurrent { get; private set; }
    public bool HasCommonCurrent => CommonCurrent is not null;
    private bool HasMultipleCommonMethods => new object?[] { SharedModal, AdvancedSharedModal, Polyreference }.Count(r => r is not null) > 1;
    public bool CommonSelectionPending => UsePolyreference ? Polyreference?.Reconstruction is { } p && !p.Selected.Select(m => m.Key).ToHashSet().SetEquals(PolyCandidates.Where(c => c.Included).Select(c => c.Pole.Key)) :
        ShowSharedAdvanced && AdvancedSharedModal is { Scan.Selected.Count: > 0 } s && !s.Scan.Selected.Select(m => m.PoleKey).ToHashSet().SetEquals(SharedAdvancedRows.Where(c => c.Included).Select(c => c.Pole.Key));
    public string CommonSelectionNotice => CommonScanPending ? CommonScanNotice : CommonSelectionPending ? "模态勾选已更改；当前显示和导出仍使用上次计算结果。重新计算所选模态后再精修。" : "";
    public bool CommonHasMass => CommonCurrent?.Kind == CommonModalResultKind.RealModal;
    public IReadOnlyList<CommonModalParameter> CommonModes => CommonCurrent?.Modes ?? [];
    public IReadOnlyList<CommonModalChannel> CommonChannels => CommonCurrent?.Channels ?? [];
    public IReadOnlyList<CommonModalComponent> CommonComponents => CommonCurrent?.Components.Where(c => c.Number == CommonMode?.Number).ToArray() ?? [];
    public IReadOnlyList<CommonResultOption> CommonResults => !HasCommonCurrent ? [] : CommonResultChoices.Where(c => c.Kind == CommonModalResultKind.Original ||
        UsePolyreference && c.Kind == CommonModalResultKind.RealModal && Polyreference?.RealModal is not null ||
        ShowSharedAdvanced && c.Kind == CommonModalResultKind.ComplexRefinement && AdvancedSharedModal?.Refinement is not null ||
        ShowSharedAdvanced && c.Kind == CommonModalResultKind.RealModal && AdvancedSharedModal?.RealRefinement is not null)
        .Select(c => !UsePolyreference && c.Kind == CommonModalResultKind.RealModal ? new CommonResultOption(c.Kind, "共同实模态精修") : c).ToArray();
    public CommonResultOption SelectedCommonResult
    {
        get => CommonResults.FirstOrDefault(c => c.Kind == (UsePolyreference ? Polyreference?.CurrentResult : AdvancedSharedModal?.CurrentResult).GetValueOrDefault()) ?? CommonResultChoices[0];
        set { if (value is not null && CommonResults.Contains(value)) SelectCommonResult(value.Kind); }
    }
    public CommonModalResultKind? SelectedCommonResultKind
    {
        get => HasCommonCurrent ? SelectedCommonResult.Kind : null;
        set { if (value is { } kind) SelectCommonResult(kind); }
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
    public CommonModalParameter? CommonMode { get => commonMode; set { if (value is not null && CommonModes.Contains(value) && Set(ref commonMode, value)) { commonModeFocus.Select(CommonCurrent?.Fingerprint, CommonModes.Select(m => m.Key), value.Key); Changed(nameof(CommonModeKey)); Changed(nameof(CommonComponents)); Changed(nameof(CommonComponentMeaning)); Changed(nameof(CommonShapeSummary)); UpdateCommonModeMarkers(); } } }
    public string? CommonModeKey { get => CommonMode?.Key; set { if (CommonModes.FirstOrDefault(m => m.Key == value) is { } mode) CommonMode = mode; } }
    public string CommonCurve { get => commonCurve; set { if (PolyCurveChoices.Contains(value) && Set(ref commonCurve, value)) RebuildCommonCurve(); } }
    public bool CommonCompareOriginal { get => commonCompareOriginal; set { if (Set(ref commonCompareOriginal, value)) RebuildCommonCurve(); } }
    public bool CanCompareCommonOriginal => CommonCurrent is { Kind: not CommonModalResultKind.Original };
    public PlotModel? CommonFitPlot { get; private set; }
    public PlotModel? CommonResidualPlot { get; private set; }
    private LinkedFrequencyPlots? commonLinkedPlots;
    private readonly ModalVerticalViews commonVerticalViews = new();
    private string? commonPlotIdentity;
    internal CommonModalSnapshot? CommonOriginalSnapshot => !CanCompareCommonOriginal ? null : UsePolyreference
        ? CommonModalSnapshot.From(Polyreference!.WithCurrentResult(CommonModalResultKind.Original))
        : CommonModalSnapshot.From(AdvancedSharedModal!.WithCurrentResult(CommonModalResultKind.Original));
    private void UpdateCommonModeMarkers()
    {
        if (CommonFitPlot is { } fit) CommonModalPlots.MarkMode(fit, CommonMode);
        if (CommonResidualPlot is { } residual) CommonModalPlots.MarkMode(residual, CommonMode);
    }
    public string CommonCurrentSummary => CommonCurrent is not { } r ? "先在“识别与选模态”中计算所选模态。" : $"{r.Label} · {r.Modes.Count} 个模态 · {r.Channels.Count} 条频响 · {r.MinimumHz:G7}—{r.MaximumHz:G7} Hz";
    public string CommonCurrentReview => CommonCurrent?.Review ?? "";
    public string CommonComponentMeaning => CommonHasMass ? CommonMode?.Normalization ?? "参考分量为 +1；m、c、k 与这些振型分量配套使用。" : "正坐标下的相对复振型分量，参考分量归一为 1；不是质量归一化。";
    public string CommonShapeSummary => CommonMode is not { } m ? "" :
        $"第 {m.Number} 阶 · {m.FrequencyHz:G8} Hz · {(CommonHasMass ? "实振型" : "相对复振型")} · 归一化参考：{CommonComponents.FirstOrDefault()?.Reference}";
    private RelayCommand? exportCommonShapesCommand;
    public RelayCommand ExportCommonShapesCommand => exportCommonShapesCommand ??= new(() =>
    {
        if (PrepareCommonExport()) SelectedExportContentKind = ExportContent.CommonShapes;
    }, () => !IsBusy && HasCommonCurrent);
    private RelayCommand? commonIdentifyCommand, commonResultsCommand, commonExportCommand, commonRefinedExportCommand, clearCommonRefinementCommand, resetCommonZoomCommand;
    public RelayCommand ResetCommonZoomCommand => resetCommonZoomCommand ??= new(() => { commonVerticalViews.Reset(); commonLinkedPlots?.Reset(); }, () => !IsBusy && HasCommonCurrent);
    public RelayCommand CommonIdentifyCommand => commonIdentifyCommand ??= new(() => CommonWorkflowStep = 1, () => true);
    public RelayCommand CommonResultsCommand => commonResultsCommand ??= new(() => CommonWorkflowStep = 2, () => true);
    public RelayCommand ExportCommonCurrentCommand => commonExportCommand ??= new(() => PrepareCommonExport(), () => !IsBusy && HasCommonCurrent);
    public RelayCommand ExportCommonRefinedCommand => commonRefinedExportCommand ??= new(() =>
    {
        if (SelectCommonResult(UsePolyreference ? CommonModalResultKind.RealModal : CommonModalResultKind.ComplexRefinement)) PrepareCommonExport();
    }, () => !IsBusy && (UsePolyreference ? Polyreference?.RealModal is not null : AdvancedSharedModal?.Refinement is not null));
    public RelayCommand ClearCommonRefinementCommand => clearCommonRefinementCommand ??= new(() =>
    {
        if (UsePolyreference)
        {
            ClearMatrixDynamicsCommand.Execute(null); CommonWorkflowStep = 2; return;
        }
        else if (AdvancedSharedModal?.CurrentResult == CommonModalResultKind.RealModal) ClearSharedRealCommand.Execute(null);
        else ClearSharedRefinementCommand.Execute(null);
        CommonWorkflowStep = 2; MarkProjectChanged(); RefreshCommonCurrent();
    }, () => !IsBusy && CommonCurrent is { Kind: not CommonModalResultKind.Original } &&
        (UsePolyreference ? Polyreference?.RealModal is not null :
            CommonCurrent.Kind == CommonModalResultKind.RealModal ? AdvancedSharedModal?.RealRefinement is not null : AdvancedSharedModal?.Refinement is not null));
    private void NotifyCommonWorkflow()
    {
        foreach (var n in new[] { nameof(CommonWorkflowStep), nameof(ShowCommonInput), nameof(ShowCommonIdentification), nameof(ShowCommonResults), nameof(ShowCommonCurrent), nameof(ShowCommonLocalResults), nameof(CommonResultStepLabel) }) Changed(n);
    }
    private void RefreshCommonCurrent()
    {
        CommonCurrent = UsePolyreference ? Polyreference?.Reconstruction is null ? null : CommonModalSnapshot.From(Polyreference) :
            ShowSharedAdvanced && AdvancedSharedModal?.Scan.Selected.Count > 0 ? CommonModalSnapshot.From(AdvancedSharedModal) : null;
        commonChannel = CommonChannels.FirstOrDefault(c => c.Definition.Id == commonChannel?.Definition.Id) ?? CommonChannels.FirstOrDefault();
        var modeKey = commonModeFocus.Resolve(CommonCurrent?.Fingerprint, CommonModes.Select(m => m.Key));
        commonMode = CommonModes.FirstOrDefault(m => m.Key == modeKey);
        foreach (var n in new[] { nameof(CommonCurrent), nameof(HasCommonCurrent), nameof(CommonHasMass), nameof(CommonModes), nameof(CommonChannels), nameof(CommonComponents), nameof(CommonResults), nameof(SelectedCommonResult), nameof(SelectedCommonResultKind), nameof(CommonChannel), nameof(CommonChannelId), nameof(CommonMode), nameof(CommonModeKey), nameof(CommonCurrentSummary), nameof(CommonCurrentReview), nameof(CanCompareCommonOriginal), nameof(CommonComponentMeaning), nameof(CommonShapeSummary) }) Changed(n);
        RestoreCommonSearch(); NotifyCommonWorkflow(); RebuildCommonCurve(); RefreshCommonCommands();
    }
    private void RefreshCommonCommands()
    {
        viewCommonComplexResult?.Refresh(); viewCommonRealResult?.Refresh();
        commonExportCommand?.Refresh(); exportCommonShapesCommand?.Refresh(); commonRefinedExportCommand?.Refresh(); clearCommonRefinementCommand?.Refresh(); resetCommonZoomCommand?.Refresh();
        restoreCommonScanSettingsCommand?.Refresh(); commonInputsCommand?.Refresh();
        sharedSearch?.RefreshCommands();matrixSearch?.RefreshCommands();sharedRealSearch?.RefreshCommands();
        foreach (var name in new[] { nameof(SharedScanPending), nameof(CommonScanPending), nameof(CommonScanNotice),
            nameof(CommonCalculationPending), nameof(CommonSelectionPending), nameof(CommonSelectionNotice) }) Changed(name);
    }
    private void RebuildCommonCurve()
    {
        var identity = CommonCurrent is { } current ? $"{current.Fingerprint}:{current.MinimumHz:R}:{current.MaximumHz:R}" : null;
        var range = identity == commonPlotIdentity ? commonLinkedPlots?.Range : null;
        commonVerticalViews.BeginUpdate(identity);
        commonLinkedPlots?.Dispose(); commonLinkedPlots = null; commonPlotIdentity = identity;
        CommonFitPlot = CommonResidualPlot = null;
        if (CommonChannel is { } channel && CommonCurrent is { } r)
        {
            var original = CommonCompareOriginal ? CommonOriginalSnapshot?.Channels.Single(c => c.Definition.Id == channel.Definition.Id) : null;
            CommonFitPlot = CommonModalPlots.Create(r, channel, CommonCurve, CommonMode, original);
            CommonFitPlot.Title = channel.Name + " · " + r.Label;
            CommonResidualPlot = CommonModalPlots.Create(r, channel, CommonCurve, CommonMode, original, residual: true);
            commonVerticalViews.Attach(channel.Definition.Id, CommonCurve, CommonFitPlot);
            commonVerticalViews.Attach(channel.Definition.Id, "残差幅值", CommonResidualPlot);
            commonLinkedPlots = new([CommonFitPlot, CommonResidualPlot], r.MinimumHz, r.MaximumHz);
            if (range is { } limits) commonLinkedPlots.SetRange(limits.Low, limits.High);
        }
        Changed(nameof(CommonFitPlot)); Changed(nameof(CommonResidualPlot));
    }
    private static readonly ExportContentOption[] CommonExportContents = [new(ExportContent.CommonParameters, "共同模态参数（含振型）"), new(ExportContent.CommonCurves, "实测、拟合与残差"), new(ExportContent.CommonContributions, "各频响的模态贡献"), new(ExportContent.CommonShapes, "振型分量（逐测点）")];
    public bool IsCommonCurrentExport => exportSource?.Kind is ExportSource.AdvancedSharedModes or ExportSource.PolyreferenceModes && CommonExportContents.Any(c => c.Kind == exportContent.Kind);
    public IReadOnlyList<CommonResultOption> CommonExportResults => CommonResultChoices.Where(c => c.Kind == CommonModalResultKind.Original ||
        exportSource?.Kind == ExportSource.PolyreferenceModes && c.Kind == CommonModalResultKind.RealModal && Polyreference?.RealModal is not null ||
        exportSource?.Kind == ExportSource.AdvancedSharedModes && c.Kind == CommonModalResultKind.ComplexRefinement && AdvancedSharedModal?.Refinement is not null ||
        exportSource?.Kind == ExportSource.AdvancedSharedModes && c.Kind == CommonModalResultKind.RealModal && AdvancedSharedModal?.RealRefinement is not null)
        .Select(c => exportSource?.Kind == ExportSource.AdvancedSharedModes && c.Kind == CommonModalResultKind.RealModal ? new CommonResultOption(c.Kind, "共同实模态精修") : c).ToArray();
    public CommonResultOption SelectedCommonExportResult
    {
        get => CommonExportResults.FirstOrDefault(c => c.Kind == (exportSource?.Kind == ExportSource.PolyreferenceModes ? Polyreference?.CurrentResult : AdvancedSharedModal?.CurrentResult).GetValueOrDefault()) ?? CommonResultChoices[0];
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
    public CommonModalResultKind? SelectedCommonExportResultKind
    {
        get => SelectedCommonExportResult.Kind;
        set { if (CommonExportResults.FirstOrDefault(r => r.Kind == value) is { } result) SelectedCommonExportResult = result; }
    }
    private string CommonExportSummary
    {
        get
        {
            if (CommonExportSnapshot is not { } r) return "尚无共同模态重构。";
            var review = r.Kind == CommonModalResultKind.RealModal && exportSource?.Kind == ExportSource.PolyreferenceModes && Polyreference?.RealModal?.NeedsReview == true
                ? "需复核，可导出。" : "";
            return $"{r.Label} · {r.Modes.Count} 个模态 · {r.Channels.Count} 条频响\n{r.MinimumHz:G7}—{r.MaximumHz:G7} Hz · {exportContent.Label} · CSV · {(EnglishDynamicsTable ? "英文列名" : "中文列名")}\n{review}{r.Review}\n与共同模态页面的当前结果一致。";
        }
    }
    public bool PrepareCommonExport()
    {
        if (IsBusy || !HasCommonCurrent) return false;
        SelectedExportSource = ExportSources.Single(s => s.Kind == (UsePolyreference ? ExportSource.PolyreferenceModes : ExportSource.AdvancedSharedModes));
        ShowExportDiagnostics = false; SelectedExportContent = ExportContents.Single(c => c.Kind == ExportContent.CommonParameters); SelectedTab = 6; return true;
    }
}
