using System.Globalization;
using System.IO;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Desktop.ViewModels;

public sealed class SignalRecordChoice(SignalRecentRecord record)
{
    public SignalRecentRecord Record { get; } = record;
    public string Path => Record.Path;
    public string Label => $"{System.IO.Path.GetFileName(Path)} · {Record.Samples / Record.RateHz:G5} s · {(Record.Origin == SignalOrigin.Simulation ? "模拟" : "硬件")}";
    public string Details => $"{Record.StartedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss} · {(File.Exists(Path) ? "文件可用" : "文件缺失，请定位")}";
}

public sealed partial class MainWindowViewModel
{
    private SignalWorkspaceStore? signalWorkspaceStore;
    private IDisposable? signalWorkspaceLease;
    private bool signalWorkspaceReadOnly;
    private bool signalWorkspaceInitialized, signalDraftRestoring, signalWorkspaceSaving;
    private long signalWorkspaceRevision, signalWorkspaceSaved;
    private Task<bool> signalWorkspaceSaveTask = Task.FromResult(true);
    private SignalRecordChoice? selectedSignalRecord;
    private string signalWorkspaceStatus = "本次会话的分析草稿；计算结果需重新生成。";
    private SignalAnalysisRecipe? pendingSignalRecipe;
    public string SignalWorkspaceStatus { get => signalWorkspaceStatus; private set => Set(ref signalWorkspaceStatus, value); }
    public bool IsSignalWorkspaceReadOnly => signalWorkspaceReadOnly;
    public bool HasUnsavedSignalWorkspace => signalWorkspaceStore is not null && !signalWorkspaceReadOnly && signalWorkspaceRevision != signalWorkspaceSaved;
    public bool HasPendingSignalRecipe => pendingSignalRecipe is not null;
    public bool CanManageSignalRecord => !IsBusy && SelectedSignalRecord is not null;
    public bool CanSaveSignalRecipe => CanAnalyzeSignal;
    public string SelectedSignalNote
    {
        get => SelectedSignalRecord?.Record.Note ?? "";
        set
        {
            if (!CanManageSignalRecord || value is null || value.Length > 2000 || SelectedSignalRecord!.Record.Note == value) return;
            var entry = SelectedSignalRecord.Record with { Note = value };
            ReplaceSignalChoice(SelectedSignalRecord, entry); TrackProjectSignal(entry); QueueSignalWorkspaceSave();
        }
    }
    public SignalRecordChoice? SelectedSignalRecord
    {
        get => selectedSignalRecord;
        set
        {
            if (Set(ref selectedSignalRecord, value))
            {
                Changed(nameof(SelectedSignalNote)); Changed(nameof(CanManageSignalRecord)); OpenSelectedSignalCommand?.Refresh();
            }
        }
    }

    // Only the real application supplies its per-user path. Tests and offscreen windows remain isolated.
    public async Task InitializeSignalWorkspaceAsync(string path, bool reopenLast = true)
    {
        if (signalWorkspaceInitialized || IsBusy) return;
        signalWorkspaceInitialized = true; IsBusy = true;
        SignalWorkspace state;
        var store = new SignalWorkspaceStore(path);
        try
        {
            try { signalWorkspaceLease = store.AcquireWriterLease(); }
            catch (IOException e) when ((e.HResult & 0xffff) is 32 or 33)
            { signalWorkspaceReadOnly = true; Changed(nameof(IsSignalWorkspaceReadOnly)); }
            state = await Task.Run(() => store.ReadAsync()); signalWorkspaceStore = store;
            SignalRecords.Clear(); foreach (var entry in state.Records) SignalRecords.Add(new(entry));
            SelectedSignalRecord = SignalRecords.FirstOrDefault(r => r.Record.Id == state.ActiveId) ?? SignalRecords.FirstOrDefault();
            SignalWorkspaceStatus = signalWorkspaceReadOnly ? ReadOnlySignalWorkspaceMessage : "最近记录与草稿已载入；原始记录独立保存。";
        }
        catch (Exception e) when (IsSignalError(e))
        {
            signalWorkspaceLease?.Dispose(); signalWorkspaceLease = null;
            // Never overwrite an unreadable or newer-version workspace with an empty list.
            SignalWorkspaceStatus = "工作区未载入，自动保存已停用；原文件保留。";
            ErrorMessage = $"无法读取工作区 {store.FilePath}：{e.Message}"; return;
        }
        finally { IsBusy = false; RefreshSignalCommands(); }
        if (reopenLast && state.ActiveId is { } id && SignalRecords.FirstOrDefault(r => r.Record.Id == id) is { } active)
        {
            if (File.Exists(active.Path))
            {
                suppressProjectSignalTracking = true;
                try { await OpenSignalAsync(active.Path, active.Record); }
                finally { suppressProjectSignalTracking = false; }
            }
            else { SelectedTab = 10; SignalWorkspaceStatus = "上次记录已移动或缺失；在“最近记录”中定位原文件即可恢复草稿。" + (signalWorkspaceReadOnly ? "\n" + ReadOnlySignalWorkspaceMessage : ""); }
        }
    }

    private SignalAnalysisDraft CurrentSignalDraft() => new(signalChannel, signalStart, signalEnd, signalLength,
        signalOverlap, signalWindow.Kind, signalRemoveMean, signalCurve.Kind,
        signalCalibrations.Length == 2 ? signalCalibrations[0].Input() : null, signalCalibrations.Length == 2 ? signalCalibrations[1].Input() : null,
        signalCalibrations.Length == 2 ? null : signalCalibrations.Select(c => c.Input()).ToArray());

    private void ApplySignalDraft(SignalAnalysisDraft draft)
    {
        draft.ValidateShape();
        signalChannel = draft.Channel; signalStart = draft.StartSeconds; signalEnd = draft.EndSeconds; signalLength = draft.SegmentLength;
        signalOverlap = draft.OverlapPercent; signalWindow = SignalWindows.Single(w => w.Kind == draft.Window);
        signalRemoveMean = draft.RemoveMean; signalCurve = SignalCurves.Single(c => c.Kind == draft.Curve);
        foreach (var calibration in signalCalibrations) calibration.Edited -= SignalCalibrationEdited;
        signalCalibrations = draft.Inputs().Select(c => new SignalCalibrationDraft(c, () => !IsBusy)).ToArray();
        foreach (var calibration in signalCalibrations) calibration.Edited += SignalCalibrationEdited;
        foreach (var name in new[] { nameof(SelectedSignalChannel), nameof(SignalStartSeconds), nameof(SignalEndSeconds), nameof(SignalSegmentLength),
            nameof(SignalOverlap), nameof(SignalWindow), nameof(SignalRemoveMean), nameof(SignalCurve), nameof(SignalCalibration) }) Changed(name);
    }

    private void TrackAttachedSignal(SignalFileReader reader)
    {
        var owned = ProjectSignalRecords.FirstOrDefault(r => r.Value.Record.Id == reader.Header.Id)?.Value.Record;
        var previous = owned ?? SignalRecords.FirstOrDefault(r => r.Record.Id == reader.Header.Id)?.Record;
        if ((owned is not null || signalWorkspaceStore is not null) && previous is not null && previous.Matches(reader)) ApplySignalDraft(previous.Draft);
        foreach (var old in SignalRecords.Where(r => r.Record.Id == reader.Header.Id || string.Equals(r.Path, reader.FilePath, StringComparison.OrdinalIgnoreCase)).ToArray()) SignalRecords.Remove(old);
        var entry = new SignalRecentRecord(reader.FilePath, reader.Header.Id, reader.SampleCount, reader.Header.ActualRateHz,
            reader.Footer.Completion, reader.Header.StartedUtc, reader.Header.Origin, previous?.Note ?? "", CurrentSignalDraft(),
            previous?.Matches(reader) == true ? previous.Regions : null);
        var choice = new SignalRecordChoice(entry); SignalRecords.Insert(0, choice);
        while (SignalRecords.Count > SignalWorkspace.MaximumRecords) SignalRecords.RemoveAt(SignalRecords.Count - 1);
        SelectedSignalRecord = choice;
        RestoreSignalRegions(entry.Regions);
        TrackProjectSignal(entry, attached: true);
    }

    private void CaptureSignalDraft()
    {
        if (signalDraftRestoring || signalReader is null) return;
        // Removing a recent item leaves the open data usable without silently adding it back on the next keystroke.
        var choice = SignalRecords.FirstOrDefault(r => r.Record.Id == signalReader.Header.Id);
        if (choice is null)
        {
            var owned = ProjectSignalRecords.FirstOrDefault(r => r.Value.Record.Id == signalReader.Header.Id);
            if (owned is not null) TrackProjectSignal(owned.Value.Record with { Draft = CurrentSignalDraft(), Regions = SnapshotSignalRegions() });
            return;
        }
        var entry = choice.Record with { Draft = CurrentSignalDraft(), Regions = SnapshotSignalRegions() };
        ReplaceSignalChoice(choice, entry); TrackProjectSignal(entry); QueueSignalWorkspaceSave();
    }

    private void ReplaceSignalChoice(SignalRecordChoice old, SignalRecentRecord entry)
    {
        var selected = ReferenceEquals(SelectedSignalRecord, old); var replacement = new SignalRecordChoice(entry);
        SignalRecords[SignalRecords.IndexOf(old)] = replacement;
        if (selected) SelectedSignalRecord = replacement;
    }

    public void RemoveSelectedSignalRecord()
    {
        if (!CanManageSignalRecord) return;
        SignalRecords.Remove(SelectedSignalRecord!); SelectedSignalRecord = SignalRecords.FirstOrDefault();
        QueueSignalWorkspaceSave(); RefreshSignalCommands(); StatusText = "已从最近记录移除；磁盘上的原始文件未删除。";
    }

    private void QueueSignalWorkspaceSave()
    {
        if (signalWorkspaceStore is null) return;
        if (signalWorkspaceReadOnly) { SignalWorkspaceStatus = ReadOnlySignalWorkspaceMessage; return; }
        signalWorkspaceRevision++; Changed(nameof(HasUnsavedSignalWorkspace));
        SignalWorkspaceStatus = "草稿正在自动保存…";
        if (!signalWorkspaceSaving) signalWorkspaceSaveTask = SaveSignalWorkspaceLoopAsync();
    }

    private async Task<bool> SaveSignalWorkspaceLoopAsync()
    {
        signalWorkspaceSaving = true;
        try
        {
            while (HasUnsavedSignalWorkspace)
            {
                await Task.Delay(300);
                var revision = signalWorkspaceRevision;
                var active = SignalRecords.FirstOrDefault(r => r.Record.Id == signalReader?.Header.Id)?.Record.Id;
                var snapshot = SignalWorkspace.Empty with { ActiveId = active, Records = SignalRecords.Select(r => r.Record).ToArray() };
                if (snapshot.Records.Any(r => r.Draft.Channels is not null)) snapshot = snapshot with { Version = 4 };
                await Task.Run(() => signalWorkspaceStore!.SaveAsync(snapshot));
                signalWorkspaceSaved = revision;
            }
            SignalWorkspaceStatus = "最近记录、草稿与区段参数已自动保存到本机；恢复后需重新计算。";
            Changed(nameof(HasUnsavedSignalWorkspace)); return true;
        }
        catch (Exception e) when (IsSignalError(e))
        {
            SignalWorkspaceStatus = "草稿保存失败，尚未保存的修改仍在当前窗口；关闭时可重试。";
            ErrorMessage = "无法保存信号工作区：" + e.Message; return false;
        }
        finally { signalWorkspaceSaving = false; }
    }

    public async Task<bool> FlushSignalWorkspaceAsync()
    {
        if (signalWorkspaceSaving) return await signalWorkspaceSaveTask;
        if (!HasUnsavedSignalWorkspace) return true;
        signalWorkspaceSaveTask = SaveSignalWorkspaceLoopAsync(); return await signalWorkspaceSaveTask;
    }

    private const string ReadOnlySignalWorkspaceMessage = "另一窗口正在保存本机工作区；本窗口的草稿、备注与区段仅在本次会话保留，可另存分析方案或集合。关闭其他窗口后重新打开本窗口可恢复自动保存。";
    private void DisposeSignalWorkspace()
    {
        var lease = signalWorkspaceLease; signalWorkspaceLease = null;
        if (lease is null) return;
        if (signalWorkspaceSaveTask.IsCompleted) lease.Dispose();
        else _ = ReleaseSignalWorkspaceLeaseAsync(signalWorkspaceSaveTask, lease);
    }
    private static async Task ReleaseSignalWorkspaceLeaseAsync(Task task, IDisposable lease)
    { try { await task.ConfigureAwait(false); } finally { lease.Dispose(); } }

    public async Task RelinkSelectedSignalAsync(string path)
    {
        if (!CanManageSignalRecord) return;
        await OpenSignalAsync(path, SelectedSignalRecord!.Record);
    }

    public Task RelinkSignalRecipeAsync(string path) => pendingSignalRecipe is { } recipe && !IsBusy
        ? ApplySignalRecipeAsync(recipe, path) : Task.CompletedTask;

    private async Task ApplySignalRecipeAsync(SignalAnalysisRecipe recipe, string recordingPath)
    {
        using var cancel = new CancellationTokenSource(); signalCancellation = cancel; IsBusy = true; ErrorMessage = "";
        var progress = BeginSignalProgress("校验方案原始记录"); SignalFileReader? candidate = null;
        try
        {
            candidate = await Task.Run(() => SignalFileReader.OpenAsync(recordingPath, cancel.Token, progress));
            cancel.Token.ThrowIfCancellationRequested();
            if (candidate.Header.Id != recipe.RecordingId || candidate.SampleCount != recipe.RecordingSamples || candidate.Header.ActualRateHz != recipe.ActualRateHz || candidate.Footer.Completion != recipe.Completion)
                throw new FormatException("分析方案对应的原始记录已改变或不是同一份记录。");
            recipe.Options.Validate(candidate.SampleCount, candidate.Header.Channels.Count);
            await VerifyProjectSignalCandidateAsync(candidate, cancel.Token);
            AttachSignal(candidate); candidate = null;
            var o = recipe.Options;
            signalChannel = o.Channel; signalStart = (o.StartSample / recipe.ActualRateHz).ToString("G17", CultureInfo.InvariantCulture);
            signalEnd = ((o.StartSample + o.SampleCount) / recipe.ActualRateHz).ToString("G17", CultureInfo.InvariantCulture);
            signalLength = o.SegmentLength.ToString(CultureInfo.InvariantCulture); signalOverlap = o.OverlapPercent; signalRemoveMean = o.RemoveMean;
            signalWindow = SignalWindows.Single(w => w.Kind == o.Window); RestoreSignalCalibrations(o.Calibrations);
            foreach (var name in new[] { nameof(SelectedSignalChannel), nameof(SignalStartSeconds), nameof(SignalEndSeconds), nameof(SignalSegmentLength), nameof(SignalOverlap), nameof(SignalRemoveMean), nameof(SignalWindow) }) Changed(name);
            pendingSignalRecipe = null; Changed(nameof(HasPendingSignalRecipe));
            InvalidateSignalResult(); SelectedTab = 10; StatusText = "已恢复分析方案，待计算；定位后的路径可另存为新方案。";
        }
        catch (OperationCanceledException) { StatusText = "已取消打开分析方案，当前记录保留。"; }
        catch (Exception e) when (IsSignalError(e)) { ErrorMessage = e.Message; }
        finally { candidate?.Dispose(); signalCancellation = null; EndSignalProgress(); IsBusy = false; }
    }
}
