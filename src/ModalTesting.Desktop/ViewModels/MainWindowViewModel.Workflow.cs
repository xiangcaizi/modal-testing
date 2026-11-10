using System.Collections.ObjectModel;
using ModalTesting.Core.Signals;

namespace ModalTesting.Desktop.ViewModels;

public enum FrequencySourceKind { SignalRecord, SavedH1, ImportedFrf, LegacyImpacts }
public sealed record FrequencySourceChoice(FrequencySourceKind Kind, string Label);

public sealed partial class MainWindowViewModel
{
    private bool modalWorkflow;
    private FrequencySourceKind frequencySource;
    private SignalTransferEditorModel? transferDraft, savedTransfer;
    private SignalTransferInput? savedTransferInput;
    private string transferRecordTitle = "";
    private bool refreshingFrequencySources;
    public IReadOnlyList<string> WorkflowChoices { get; } = ["信号测量", "频响与模态"];
    public int WorkflowIndex
    {
        get => modalWorkflow ? 1 : 0;
        set
        {
            if (IsBusy || value is < 0 or > 1) return;
            if (modalWorkflow == (value == 1)) return;
            SetModalWorkflow(value == 1);
            if (!modalWorkflow && IsModalPage(SelectedTab)) SelectedTab = 0;
            MarkWorkbenchChanged();
        }
    }
    public bool IsModalWorkflow => modalWorkflow;
    public bool IsFrequencyDraftContext => SelectedTab == 4 && frequencySource == FrequencySourceKind.SignalRecord;
    public bool ShowMeasurementContext => modalWorkflow && !IsSignalWorkspace && !IsFrequencyDraftContext;
    public bool ShowSignalContext => !ShowMeasurementContext;
    public bool ShowLegacyImpactNavigation => modalWorkflow && HasLegacyImpactRecords;
    public string WorkflowTitle => modalWorkflow ? "频响与模态分析" : "信号测量与后处理";
    public string WorkflowDescription => modalWorkflow ? "先计算频响与相干，再按需拟合模态；每个频响项对应一对激励与响应。" : "记录任意已配置通道，完成波形、频谱和统计分析；无需填写激励点。";
    public string WorkflowSteps => modalWorkflow ? "通道与传感器 → 同步采集 → 信号后处理 / 敲击复核 → 频响与相干 → 模态拟合 → 振型与导出" : "通道与传感器 → 信号采集 → 信号后处理 → 保存 / 导出，完成测量。";
    private static bool IsModalPage(int tab) => tab is 1 or 2 or 3 or 4 or 6 or 7 or 8;
    private void SetModalWorkflow(bool value)
    {
        if (modalWorkflow == value) return;
        modalWorkflow = value;
        foreach (var name in new[] { nameof(IsModalWorkflow), nameof(WorkflowIndex), nameof(WorkflowTitle), nameof(WorkflowDescription), nameof(WorkflowSteps), nameof(ProjectContents) }) Changed(name);
        RefreshWorkbenchContext();
    }

    private static readonly FrequencySourceChoice SignalRecordChoice = new(FrequencySourceKind.SignalRecord, "信号记录选段");
    private static readonly FrequencySourceChoice SavedH1Choice = new(FrequencySourceKind.SavedH1, "当前频响项 · H1 来源快照");
    private static readonly FrequencySourceChoice ImportedFrfChoice = new(FrequencySourceKind.ImportedFrf, "当前频响项 · 导入 FRF");
    private static readonly FrequencySourceChoice LegacyImpactsChoice = new(FrequencySourceKind.LegacyImpacts, "当前频响项 · 旧敲击记录");
    public ObservableCollection<FrequencySourceChoice> FrequencySources { get; } = [SignalRecordChoice];
    public FrequencySourceChoice? SelectedFrequencySource
    {
        get => FrequencySources.FirstOrDefault(s => s.Kind == frequencySource);
        set { if (IsBusy || refreshingFrequencySources || value is null || value.Kind == frequencySource || !FrequencySources.Contains(value)) return; frequencySource = value.Kind; RefreshFrequencyWorkspace(); MarkWorkbenchChanged(); }
    }
    public FrequencySourceKind? SelectedFrequencySourceKind
    {
        get => SelectedFrequencySource?.Kind;
        set { if (value is { } kind) SelectedFrequencySource = FrequencySources.FirstOrDefault(s => s.Kind == kind); }
    }
    public SignalTransferEditorModel? FrequencyTransferEditor => frequencySource == FrequencySourceKind.SignalRecord ? transferDraft : frequencySource == FrequencySourceKind.SavedH1 ? savedTransfer : null;
    public bool ShowTransferEditor => FrequencyTransferEditor is not null;
    public bool ShowLegacyFrequency => frequencySource == FrequencySourceKind.LegacyImpacts;
    public bool ShowImportedFrequency => frequencySource == FrequencySourceKind.ImportedFrf;
    public bool ShowFrequencyEmpty => !ShowTransferEditor && !ShowLegacyFrequency && !ShowImportedFrequency;
    public MainWindowViewModel? LegacyFrequencyContext => ShowLegacyFrequency ? this : null;
    public MainWindowViewModel? ImportedFrequencyContext => ShowImportedFrequency ? this : null;
    public bool CanPrepareFrequencyRecord => CanAnalyzeSignal;
    public bool CanEnterModalFromFrequency => !IsBusy && (frequencySource == FrequencySourceKind.SignalRecord
        ? transferDraft is { } draft && (draft.CanAdd || draft.IsAddedToProject)
        : frequencySource == FrequencySourceKind.LegacyImpacts ? HasSpectra : HasData);
    public string EnterModalFromFrequencyLabel => frequencySource == FrequencySourceKind.SignalRecord && transferDraft?.IsAddedToProject != true
        ? "加入工程并进入模态分析 →" : "进入模态分析 →";
    public string EnterModalFromFrequencyHelp => frequencySource == FrequencySourceKind.SignalRecord
        ? transferDraft is null ? "先准备选段并计算 H1。" : transferDraft.HasResults ? transferDraft.BandError.Length > 0 ? transferDraft.BandError
            : "将当前有效频段作为频响项，继续选择拟合频段和阶数；不会自动执行拟合。" : "先复核敲击并计算 H1，或计算连续 H1。"
        : "使用当前频响项继续选择拟合频段和阶数。";
    public string FrequencyContext => frequencySource == FrequencySourceKind.SignalRecord
        ? transferDraft is not null ? $"信号选段草稿 · {transferRecordTitle} · 使用准备时的选段与换算设置。" : "从信号后处理选择时间段并核对各通道灵敏度，再准备 H1 分析。普通信号测量无需进入此步骤。"
        : $"工程频响项：{CurrentMeasurement?.Name} · " + (frequencySource == FrequencySourceKind.SavedH1 ? "频响项的只读 H1 来源快照；与当前打开的信号文件独立。" : frequencySource == FrequencySourceKind.LegacyImpacts ? "旧敲击记录的频响计算。" : "导入的复数 FRF；文件未提供相干，不能从 FRF 单独推算相干。");
    public bool PrepareFrequencyWorkspace(Func<string, bool>? confirmReplace = null)
    {
        if (!CanPrepareFrequencyRecord) return false;
        try
        {
            if (FrequencyPreparationMessage is { Length: > 0 } reason) { ErrorMessage = reason; return false; }
            var candidate = CreateSignalTransferEditor();
            if (frequencyDrafts.ContainsKey(candidate.Header.Id) &&
                (confirmReplace is null || !confirmReplace("重新准备会替换本记录的 H1 草稿，包括参数、复核决定和计算结果；已加入工程的频响项保留。采用后处理最新选段与换算设置继续？"))) return false;
            if (IsBusy || signalReader?.Header.Id != candidate.Header.Id) return false;
            AddCurrentSignalToProject();
            if (ShowAddCurrentSignalToProject) return false;
            RegisterFrequencyDraft(candidate);
            transferDraft = candidate; transferRecordTitle = SignalRecordTitle; frequencySource = FrequencySourceKind.SignalRecord;
            RefreshFrequencyWorkspace(); SelectedTab = 4;
            MarkWorkbenchChanged();
            StatusText = "已准备频响草稿；切换页面或记录后仍可继续。Ctrl+S 保存草稿和原始记录。";
            return true;
        }
        catch (Exception error) when (IsSignalError(error)) { ErrorMessage = error.Message; return false; }
    }
    public void OpenSavedFrequencyWorkspace()
    {
        if (!CanViewSignalTransfer) return;
        frequencySource = FrequencySourceKind.SavedH1; RefreshFrequencyWorkspace(); SelectedTab = 4;
    }
    public void EnterModalFromFrequency()
    {
        if (!CanEnterModalFromFrequency) return;
        if (frequencySource == FrequencySourceKind.SignalRecord && transferDraft is { } draft)
        {
            if (draft.IsAddedToProject)
            {
                var input = draft.Inputs()[draft.ResultIndex];
                var existing = measurements.First(m => MatchesFrequencyInput(m.Data.SignalTransfer, input));
                CommitCurrentMeasurement(); LoadMeasurement(existing); AnalysisSource = MultiSources[0]; SelectedTab = 2;
            }
            else AddSignalTransferMeasurements(draft);
        }
        else if (frequencySource == FrequencySourceKind.LegacyImpacts) OpenSpectralAnalysisCommand.Execute(null);
        else { AnalysisSource = MultiSources[0]; SelectedTab = 2; }
    }
    private void ResetFrequencyDraft()
    { transferDraft = null; RefreshFrequencyWorkspace(); }
    private void RefreshFrequencyWorkspace()
    {
        if (!ReferenceEquals(savedTransferInput, CurrentSignalTransfer))
        { savedTransferInput = CurrentSignalTransfer; savedTransfer = CurrentSignalTransfer is null ? null : CreateSavedTransferEditor(); }
        var sources = new List<FrequencySourceChoice> { SignalRecordChoice };
        if (CurrentSignalTransfer is not null) sources.Add(SavedH1Choice);
        else if (HasData) sources.Add(ImportedFrfChoice);
        if (HasLegacyImpactRecords) sources.Add(LegacyImpactsChoice);
        if (frequencySource == FrequencySourceKind.SignalRecord && signalReader is null && transferDraft is null && sources.Count > 1) frequencySource = sources[1].Kind;
        if (!sources.Any(s => s.Kind == frequencySource)) frequencySource = sources.Count > 1 ? sources[1].Kind : FrequencySourceKind.SignalRecord;
        refreshingFrequencySources = true;
        try
        {
            // Keep item identity and the collection stable while WPF updates its selection box.
            foreach (var obsolete in FrequencySources.Where(s => !sources.Contains(s)).ToArray()) FrequencySources.Remove(obsolete);
            for (var i = 0; i < sources.Count; i++) if (!FrequencySources.Contains(sources[i])) FrequencySources.Insert(i, sources[i]);
            foreach (var name in new[] { nameof(SelectedFrequencySource), nameof(SelectedFrequencySourceKind), nameof(FrequencyTransferEditor), nameof(ShowTransferEditor),
                nameof(ShowLegacyFrequency), nameof(ShowImportedFrequency), nameof(ShowFrequencyEmpty), nameof(LegacyFrequencyContext), nameof(ImportedFrequencyContext), nameof(FrequencyContext), nameof(CanPrepareFrequencyRecord), nameof(CanEnterModalFromFrequency), nameof(EnterModalFromFrequencyLabel), nameof(EnterModalFromFrequencyHelp) }) Changed(name);
        }
        finally { refreshingFrequencySources = false; }
        RefreshWorkbenchContext();
    }
}
