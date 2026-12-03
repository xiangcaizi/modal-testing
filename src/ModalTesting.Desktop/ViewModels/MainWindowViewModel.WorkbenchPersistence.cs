using ModalTesting.Core.Signals;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private readonly Dictionary<Guid, SignalTransferEditorModel> frequencyDrafts = [];
    private readonly Dictionary<Guid, SignalPlotState> signalPlotStates = [];
    private bool workbenchReady, restoringWorkbench;
    private void RefreshFrequencyAccess()
    {
        foreach (var editor in frequencyDrafts.Values) editor.RefreshAccess();
        savedTransfer?.RefreshAccess();
        RefreshFrequencyNavigation();
    }
    public int FrequencyDraftCount => frequencyDrafts.Count;
    public bool CanOpenFrequencyWorkspace => !IsBusy && signalReader is not null && (frequencyDrafts.ContainsKey(signalReader.Header.Id) || CanAnalyzeSignal);
    public bool CanUseFrequencyDraft(SignalTransferEditorModel editor) => !IsBusy && signalReader?.Header.Id == editor.Header.Id;
    internal bool IsFrequencyDraftAdded(SignalTransferEditorModel editor)
    {
        if (!editor.HasResults) return false;
        try { return editor.Inputs().All(input => measurements.Any(m => MatchesFrequencyInput(m.Data.SignalTransfer, input))); }
        catch (Exception e) when (e is ArgumentException or FormatException or OverflowException) { return false; }
    }
    private static bool MatchesFrequencyInput(SignalTransferInput? saved, SignalTransferInput input) => saved is not null &&
        saved.Spectrum.Fingerprint == input.Spectrum.Fingerprint && saved.MinimumHz == input.MinimumHz && saved.MaximumHz == input.MaximumHz;
    internal void RefreshFrequencyNavigation()
    {
        Changed(nameof(CanEnterModalFromFrequency)); Changed(nameof(EnterModalFromFrequencyLabel)); Changed(nameof(EnterModalFromFrequencyHelp));
        RefreshWorkbenchContext();
    }
    public string FrequencyPersistenceSummary(SignalTransferEditorModel editor)
    {
        if (editor.IsSaved || IsFrequencyDraftAdded(editor)) return IsDirty ? "已加入工程 · 工程有未保存更改，请 Ctrl+S 写入磁盘。" : "已保存到工程 · 来源与结果可恢复。";
        return (IsDirty || ProjectPath is null ? "草稿尚未保存 · Ctrl+S 将保留设置、复核决定和结果。" : "草稿已随工程保存 · 可以继续复核和计算。") +
            (CanUseFrequencyDraft(editor) || IsBusy ? "" : " 打开对应原始记录后可继续计算。");
    }
    private void MarkWorkbenchChanged()
    {
        if (!workbenchReady || restoringWorkbench || restoringProject) return;
        projectRevision++; IsDirty = true; RefreshProjectState();
    }
    private void RegisterFrequencyDraft(SignalTransferEditorModel editor)
    {
        if (frequencyDrafts.TryGetValue(editor.Header.Id, out var old)) old.DraftChanged -= MarkWorkbenchChanged;
        frequencyDrafts[editor.Header.Id] = editor; editor.DraftChanged += MarkWorkbenchChanged;
        Changed(nameof(FrequencyDraftCount)); Changed(nameof(CanOpenFrequencyWorkspace));
    }
    public bool OpenFrequencyForCurrentRecord()
    {
        if (!CanOpenFrequencyWorkspace || signalReader is null) return false;
        if (!frequencyDrafts.TryGetValue(signalReader.Header.Id, out var editor)) return PrepareFrequencyWorkspace();
        transferDraft = editor; transferRecordTitle = SignalRecordTitle; frequencySource = FrequencySourceKind.SignalRecord;
        RefreshFrequencyWorkspace(); SelectedTab = 4; StatusText = "已恢复本记录的频响草稿；需要采用后处理新参数时，点击“重新准备当前选段”。"; return true;
    }
    private void RememberSignalPlots()
    {
        if (signalReader is not { } reader || !ProjectSignalRecords.Any(r => r.Value.Record.Id == reader.Header.Id)) return;
        var old = signalPlotStates.GetValueOrDefault(reader.Header.Id);
        signalPlotStates[reader.Header.Id] = new(reader.Header.Id, PlotViewMemory.Capture(SignalTimePlot) ?? old?.Time,
            PlotViewMemory.Capture(SignalSpectrumPlot) ?? old?.Spectrum);
    }
    public void RememberSignalViewChange()
    {
        if (IsBusy || restoringWorkbench || signalReader is null) return;
        var id = signalReader.Header.Id; var before = signalPlotStates.GetValueOrDefault(id);
        RememberSignalPlots();
        if (before != signalPlotStates.GetValueOrDefault(id)) MarkWorkbenchChanged();
    }
    private void RestoreSignalPlots()
    {
        if (signalReader is null || !signalPlotStates.TryGetValue(signalReader.Header.Id, out var view)) return;
        // An overview shows raw volts; a computed waveform may show engineering units.
        // Reuse its time range without applying a different unit's vertical scale to raw volts.
        if (SignalResult is not null) PlotViewMemory.Restore(SignalTimePlot, view.Time);
        else if (view.Time is { } time)
        {
            SignalTimePlot?.Axes.FirstOrDefault(a => a.Position == OxyPlot.Axes.AxisPosition.Bottom)?.Zoom(time.MinimumX, time.MaximumX);
            SignalTimePlot?.InvalidatePlot(false);
        }
        PlotViewMemory.Restore(SignalSpectrumPlot, view.Spectrum);
    }
    private void ActivateFrequencyDraft()
    {
        transferDraft = signalReader is null ? null : frequencyDrafts.GetValueOrDefault(signalReader.Header.Id);
        transferRecordTitle = SignalRecordTitle; RefreshFrequencyWorkspace(); RestoreSignalPlots();
    }
    private ProjectWorkbenchState SnapshotWorkbench()
    {
        RememberSignalPlots();
        var drafts = frequencyDrafts.Values.Select(editor => editor.CaptureDraft(ProjectSignalRecords.Single(r => r.Value.Record.Id == editor.Header.Id).Value.Record.Samples)).ToArray();
        return new(IsModalWorkflow, SelectedTab, (int)frequencySource, transferDraft?.Header.Id, drafts, signalPlotStates.Values.ToArray(), backgroundState,
            liveImpactDraft == new LiveImpactCaptureDraft() ? null : liveImpactDraft,
            CommonMethod.Id, SnapshotSingleNavigation());
    }
    private void ClearWorkbenchDrafts()
    {
        foreach (var draft in frequencyDrafts.Values) draft.DraftChanged -= MarkWorkbenchChanged;
        frequencyDrafts.Clear(); signalPlotStates.Clear(); transferDraft = null;
        liveImpactDraft = new(); liveImpactProgress = null; NotifyLiveImpacts();
        RestoreBackground(null);
        Changed(nameof(FrequencyDraftCount));
    }
    private void RestoreWorkbenchDrafts(ProjectWorkbenchState? state)
    {
        ClearWorkbenchDrafts();
        if (state is null) return;
        liveImpactDraft = state.LiveImpact ?? new(); NotifyLiveImpacts();
        RestoreBackground(state.Background);
        foreach (var draft in state.FrequencyDrafts) RegisterFrequencyDraft(SignalTransferEditorModel.RestoreDraft(this, draft));
        foreach (var view in state.SignalViews) signalPlotStates.Add(view.RecordId, view);
    }
    private void RestoreWorkbenchPosition(ProjectWorkbenchState? state)
    {
        if (state is null) return;
        var wasRestoring = restoringWorkbench; restoringWorkbench = true;
        try
        {
            if (state.CommonMethod is { } method)
            {
                usePolyreference = method == 2; useSharedAdvanced = method == 1;
                if (method == 1 && AdvancedSharedModal is not null) RestoreSharedAdvanced(AdvancedSharedModal);
                else if (method == 2 && Polyreference is not null) RestorePolyreference(Polyreference);
                else if (method == 0 && SharedModal is not null) RestoreSharedModal(SharedModal);
                NotifyCommonMethod();
                CommonWorkflowStep = HasCommonCurrent || UseSharedLocal && HasSharedModal ? 2 : 0;
            }
            transferDraft = state.FrequencyRecordId is { } id ? frequencyDrafts.GetValueOrDefault(id) : null;
            transferRecordTitle = ProjectSignalRecords.FirstOrDefault(r => r.Value.Record.Id == transferDraft?.Header.Id)?.Value.Name ?? "原始记录待定位";
            frequencySource = (FrequencySourceKind)state.FrequencySource;
            SetModalWorkflow(state.ModalWorkflow); SelectedTab = state.Page;
            RefreshFrequencyWorkspace(); RestoreSignalPlots();
        }
        finally { restoringWorkbench = wasRestoring; }
    }
    public string FrequencyPreparationMessage
    {
        get
        {
            if (signalReader is null) return "先在信号后处理中打开同步记录。";
            try
            {
                var options = SignalOptions();
                var force = Enumerable.Range(0, signalReader.Header.Channels.Count).Count(i => options.Calibrations!.ForChannel(i).Kind == SignalSensorKind.Force);
                var response = Enumerable.Range(0, signalReader.Header.Channels.Count).Count(i => options.Calibrations!.ForChannel(i).Kind == SignalSensorKind.Acceleration);
                if (force == 0 || response == 0) return "准备频响还需要：" + string.Join("、", new[] { force == 0 ? "至少一个已标定力通道" : null, response == 0 ? "至少一个已标定加速度通道" : null }.Where(x => x is not null)) + "。请在后处理逐通道设置传感器灵敏度；普通信号测量无需此步骤。";
                return "";
            }
            catch (Exception e) when (IsSignalError(e)) { return "请先检查后处理选段和换算：" + e.Message; }
        }
    }
}
