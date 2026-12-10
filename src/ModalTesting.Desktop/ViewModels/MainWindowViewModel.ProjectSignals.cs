using System.Collections.ObjectModel;
using System.IO;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;
using ModalTesting.Storage.Projects;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Desktop.ViewModels;

public sealed class ProjectSignalChoice(ProjectSignalRecord value)
{
    public ProjectSignalRecord Value { get; } = value;
    public string Label => $"{(Value.Name.Length == 0 ? Path.GetFileName(Value.Record.Path) : Value.Name)} · {Value.Record.Samples / Value.Record.RateHz:G5} s · {Value.Record.Draft.Inputs().Count} 通道";
    public string Details => !File.Exists(Value.Record.Path) ? "原始文件缺失 · 请定位" : Value.Sha256 is null ? "待随工程归档" : "已归档 · " + (Value.Analysis is null ? "分析设置已保存" : "打开时复算上次分析");
    public string FilePath => Value.Record.Path;
}

public sealed partial class MainWindowViewModel
{
    public ObservableCollection<ProjectSignalChoice> ProjectSignalRecords { get; } = [];
    private ProjectSignalChoice? selectedProjectSignal;
    private Guid? activeProjectSignal;
    private bool suppressProjectSignalTracking;
    public ProjectSignalChoice? SelectedProjectSignal
    {
        get => selectedProjectSignal;
        set { if (Set(ref selectedProjectSignal, value)) Changed(nameof(CanManageProjectSignal)); }
    }
    public bool CanManageProjectSignal => !IsBusy && SelectedProjectSignal is not null;
    public bool ShowAddCurrentSignalToProject => signalReader is not null && !ProjectSignalRecords.Any(r => r.Value.Record.Id == signalReader.Header.Id);
    public string SignalProjectMembership => signalReader is null ? "" : ShowAddCurrentSignalToProject
        ? "历史记录 · 尚未加入本工程" : "本工程记录 · Ctrl+S 保存与归档";
    public void AddCurrentSignalToProject()
    {
        if (IsBusy || !ShowAddCurrentSignalToProject) return;
        var reader = signalReader!;
        var entry = SignalRecords.FirstOrDefault(r => r.Record.Id == reader.Header.Id)?.Record ??
            new SignalRecentRecord(reader.FilePath, reader.Header.Id, reader.SampleCount, reader.Header.ActualRateHz, reader.Footer.Completion,
                reader.Header.StartedUtc, reader.Header.Origin, "", CurrentSignalDraft(), SnapshotSignalRegions());
        TrackProjectSignal(entry with { Draft = CurrentSignalDraft(), Regions = SnapshotSignalRegions() }, attached: true);
    }
    public string ProjectSignalSummary => $"本工程 {ProjectSignalRecords.Count} 份信号记录" +
        (ProjectSignalRecords.Any(r => !File.Exists(r.FilePath)) ? $" · {ProjectSignalRecords.Count(r => !File.Exists(r.FilePath))} 份缺失，请定位后保存" : "") +
        "。保存工程将归档原始数据、备注、分析设置和区段；搬移时携带同名 .data 文件夹。";

    private ProjectSignals? SnapshotProjectSignals()
    {
        CaptureSignalDraft();
        return ProjectSignalRecords.Count == 0 ? null : new(activeProjectSignal, ProjectSignalRecords.Select(r => r.Value).ToArray());
    }

    private static bool SameSignalState(SignalRecentRecord a, SignalRecentRecord b) =>
        a with { Draft = b.Draft, Regions = b.Regions } == b &&
        a.Draft with { Channels = null } == b.Draft with { Channels = null } && a.Draft.Inputs().SequenceEqual(b.Draft.Inputs()) &&
        (a.Regions is null ? b.Regions is null : b.Regions is not null && a.Regions.ActiveId == b.Regions.ActiveId &&
            a.Regions.Band == b.Regions.Band && a.Regions.Regions.SequenceEqual(b.Regions.Regions));

    private void TrackProjectSignal(SignalRecentRecord record, bool attached = false)
    {
        if (suppressProjectSignalTracking || restoringProject) return;
        var old = ProjectSignalRecords.FirstOrDefault(r => r.Value.Record.Id == record.Id);
        if (!attached && old is null) return;
        if (old is null && ProjectSignalRecords.Count >= ProjectSignals.MaximumRecords)
        { ErrorMessage = "工程已达 128 份信号记录；当前记录仍可分析，请新建工程后重新打开并归档。"; return; }
        // Metadata edits must continue referring to the archive even while the current reader still uses the imported original.
        if (old is not null) record = record with { Path = old.FilePath };
        var analysis = signalReader?.Header.Id != record.Id ? old?.Value.Analysis :
            SignalResult is { } result && result.Header.Id == record.Id ? new ProjectSignalAnalysis(ProjectSignalAnalysis.CurrentAlgorithm, result.Options) : null;
        var next = new ProjectSignalRecord(record, old?.Value.Sha256, analysis, old?.Value.Name ?? Path.GetFileName(record.Path));
        var activeChanged = attached && activeProjectSignal != record.Id;
        if (attached) activeProjectSignal = record.Id;
        if (old is not null && SameSignalState(old.Value.Record, record) && old.Value.Analysis == analysis)
        { if (activeChanged) MarkProjectSignalsChanged(); return; }
        var choice = new ProjectSignalChoice(next);
        if (old is null) ProjectSignalRecords.Add(choice); else ProjectSignalRecords[ProjectSignalRecords.IndexOf(old)] = choice;
        if (attached || ReferenceEquals(SelectedProjectSignal, old)) SelectedProjectSignal = choice;
        MarkProjectSignalsChanged();
    }

    private void MarkProjectSignalsChanged()
    {
        if (restoringProject || suppressProjectSignalTracking) return;
        projectRevision++; IsDirty = true; RefreshProjectState(); Changed(nameof(ProjectSignalSummary));
        Changed(nameof(ShowAddCurrentSignalToProject)); Changed(nameof(SignalProjectMembership)); Changed(nameof(SignalRegionPersistence));
    }

    private void RestoreProjectSignalList(ProjectSignals? signals)
    {
        ProjectSignalRecords.Clear();
        if (signals is not null) foreach (var record in signals.Records) ProjectSignalRecords.Add(new(record));
        activeProjectSignal = signals?.ActiveId;
        SelectedProjectSignal = ProjectSignalRecords.FirstOrDefault(r => r.Value.Record.Id == activeProjectSignal) ?? ProjectSignalRecords.FirstOrDefault();
        Changed(nameof(ProjectSignalSummary));
    }

    private async Task VerifyProjectSignalCandidateAsync(SignalFileReader reader, CancellationToken token)
    {
        var owned = ProjectSignalRecords.FirstOrDefault(r => r.Value.Record.Id == reader.Header.Id)?.Value;
        if (owned is not null && (!owned.Record.Matches(reader) || owned.Sha256 is { } hash &&
            await ProjectStore.HashSignalAsync(reader.FilePath, token) != hash))
            throw new FormatException("此记录与工程中的身份或归档摘要不一致；当前分析保留。");
    }

    private void ClearCurrentProjectSignal()
    {
        ReleaseSignalReader(); signalChannel = 0; RestoreSignalCalibrations(null); RestoreSignalRegions(null);
        pendingSignalRecipe = null; pendingSignalCollection = null;
        SignalLivePlot = null; lastCapturePreview = null; signalLiveChannelNames = []; NotifySignalPreviewGroups();
        signalWritten = 0; signalLiveRate = 0; signalStorage = null; NotifySignalStorage();
        SignalCapturePath = "选择文件后显示保存位置"; SignalCaptureState = "待开始";
        InvalidateSignalResult();
        foreach (var property in new[] { nameof(SignalChannels), nameof(SelectedSignalChannel), nameof(SignalRecordSummary), nameof(SignalRecordTitle),
            nameof(SignalIntegrity), nameof(SignalIntegritySummary), nameof(IsSignalInterrupted), nameof(SignalFilePath), nameof(SignalLivePlot),
            nameof(HasPendingSignalRecipe), nameof(HasPendingSignalCollection) }) Changed(property);
    }

    public async Task OpenProjectSignalAsync(string? replacementPath = null)
    {
        if (!CanManageProjectSignal) return;
        var choice = SelectedProjectSignal!;
        var entry = choice.Value;
        if (replacementPath is not null) entry = entry with { Record = entry.Record with { Path = Path.GetFullPath(replacementPath) } };
        using var cancel = new CancellationTokenSource(); projectCancellation = cancel; IsBusy = true; ErrorMessage = "";
        SignalFileReader? reader = null;
        try
        {
            StatusText = "正在核对工程原始记录并恢复分析…";
            reader = await Task.Run(() => ProjectStore.OpenArchivedSignalAsync(entry, cancel.Token));
            var result = entry.Analysis is { } analysis ? await Task.Run(() => new SignalAnalyzer().AnalyzeAsync(reader, analysis.Options, cancel.Token)) : null;
            cancel.Token.ThrowIfCancellationRequested();
            var changed = activeProjectSignal != entry.Record.Id || replacementPath is not null;
            suppressProjectSignalTracking = true;
            try
            {
                var updated = new ProjectSignalChoice(entry); ProjectSignalRecords[ProjectSignalRecords.IndexOf(choice)] = updated;
                SelectedProjectSignal = updated; activeProjectSignal = entry.Record.Id;
                AttachSignal(reader); reader = null;
                if (result is not null) PublishSignalResult(result);
                RestoreSignalPlots();
            }
            finally { suppressProjectSignalTracking = false; }
            if (changed) MarkProjectSignalsChanged();
            SelectedTab = 10; StatusText = replacementPath is null ? "已恢复工程记录、分析设置及区段。" : "已核对并定位原记录；保存工程后归档到数据文件夹。";
        }
        catch (OperationCanceledException) { StatusText = "已取消恢复，当前分析保持不变。"; }
        catch (Exception e) when (IsSignalError(e)) { ErrorMessage = "无法恢复工程信号：" + e.Message; }
        finally { reader?.Dispose(); projectCancellation = null; IsBusy = false; }
    }

    public void RemoveProjectSignal(Func<string, bool>? confirm = null)
    {
        if (!CanManageProjectSignal) return;
        var choice = SelectedProjectSignal!;
        if (frequencyDrafts.ContainsKey(choice.Value.Record.Id) && (confirm is null || !confirm("移除记录也会移除对应的频响草稿和复核决定。已加入的频响项及原始文件保留。继续？"))) return;
        if (IsBusy || !ReferenceEquals(choice, SelectedProjectSignal)) return;
        if (frequencyDrafts.Remove(choice.Value.Record.Id, out var draft)) draft.DraftChanged -= MarkWorkbenchChanged;
        signalPlotStates.Remove(choice.Value.Record.Id);
        if (BackgroundReference?.RecordId == choice.Value.Record.Id) ClearBackgroundReference();
        if (transferDraft?.Header.Id == choice.Value.Record.Id) ResetFrequencyDraft();
        Changed(nameof(FrequencyDraftCount)); Changed(nameof(CanOpenFrequencyWorkspace));
        ProjectSignalRecords.Remove(choice);
        if (activeProjectSignal == choice.Value.Record.Id) activeProjectSignal = null;
        SelectedProjectSignal = ProjectSignalRecords.FirstOrDefault(); MarkProjectSignalsChanged();
        StatusText = "已从本工程移除；原始文件和已有归档副本均保留。";
    }
}
