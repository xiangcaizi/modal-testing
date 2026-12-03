using System.Globalization;
using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Core.Acquisition;
using ModalTesting.Storage.Projects;
using ModalTesting.Storage.Signals;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private readonly ProjectStore projectStore = new();
    private bool restoringProject;
    internal bool IsRestoringCommonPresentation => restoringProject || restoringWorkbench;
    private long projectRevision;
    private CancellationTokenSource? projectCancellation;
    public string? ProjectPath { get; private set; }
    public bool ProjectRequiresSaveAs { get; private set; }
    public bool IsDirty { get; private set; }
    public bool CanSaveProject => !IsBusy;
    public string ProjectName => ProjectPath is null ? "未命名工程" : Path.GetFileNameWithoutExtension(ProjectPath);
    public string WindowTitle => $"{ProjectName}{(IsDirty ? " *" : "")} · 模态测试";
    public string ProjectLocation => ProjectPath ?? "尚未保存；可先采集或导入数据，再保存为工程。";
    public string ProjectState => ProjectRequiresSaveAs ? "旧版工程 · 保存时另存新版" : IsDirty ? "有未保存的更改" : ProjectPath is null ? "新工程" : "已保存";
    public string ProjectContents
    {
        get
        {
            var records = $"本工程 {ProjectSignalRecords.Count} 份信号记录 · {SignalCaptureSetup.Channels.Count} 个已配置通道 · {FrequencyDraftCount} 份频响草稿。";
            if (!IsModalWorkflow) return records + "波形、频谱、统计量和分析设置随工程保存；普通测量无需填写激励点。";
            var valid = measurements.Count(m => m.Definition.Id == selectedMeasurement?.Id ? HasData || HasSpectra : m.Data.Frf is not null || m.Data.Spectra is not null);
            var transfer = CurrentSignalTransfer?.Spectrum.Source;
            var h1 = transfer is null ? "" : transfer.Impacts is { } review
                ? $"已接受 {review.AcceptedCount}/{review.Candidates.Count} 次敲击 · {transfer.AverageCount} 次平均；"
                : $"连续 H1 · {transfer.AverageCount} 段平均；";
            return records + $"\n可用频响 {valid} 项，待填 {Measurements.Count - valid} 项。当前：{CurrentFrfOrigin}；{h1}" +
                $"FRF {(HasData ? Data!.Samples.Count + " 点" : "无")}；单模态 {(HasFit || HasSpectralFit ? "已拟合" : "未拟合")}；多模态 {(MultiMode is null ? "未拟合" : MultiMode.Fit.Modes.Count + " 阶")}。" +
                $"高级识别 {(AdvancedModal is null ? "未扫描" : AdvancedModal.Selected.Count == 0 ? "已扫描 / 待重构" : "已重构 " + AdvancedModal.Selected.Count + " 个极点")}。" +
                $"\n共同模态 {(SharedModal is null ? "未拟合" : SharedModal.Input.Channels.Count + " 点 / " + SharedModal.Modes.Count + " 阶")} · 结构连线 {Structure.Edges.Count} 条" +
                $"\n共享极点 {(AdvancedSharedModal is null ? "未扫描" : AdvancedSharedModal.Channels.Count + " 响应 / " + AdvancedSharedModal.Scan.Selected.Count + " 个已选极点")}" +
                $"\n多参考 pLSCF {(Polyreference is null ? "未扫描" : Polyreference.Scan.Input.Layout.Columns.Count + " 参考 / " + (Polyreference.Reconstruction?.Selected.Count ?? 0) + " 个已重构候选")}" +
                (HasModalData ? $" · 导入模态参数 {ModalData!.Modes.Count} 阶" : "") +
                (impacts.Count > 0 ? $"\n历史敲击记录 {impacts.Count} 条；旧 H1 {(spectra is null ? "未计算" : spectra.AverageCount + " 次平均")}。" : "") +
                (VoltageRecord is null ? "" : $"\n历史硬件电压记录 {VoltageRecord.Samples.Count} 点/通道。");
        }
    }

    public ModalProject CaptureProject()
    {
        CommitCurrentMeasurement();
        var signals = SnapshotProjectSignals();
        return new ModalProject(measurements, CurrentMeasurement!.Id, ModalData, SelectedMode?.Number, VoltageRecord, SharedModal, Structure, SignalCaptureSetup, signals, SignalSensors, SnapshotWorkbench(), AdvancedSharedModal, Cmif, Polyreference, AnalysisVersions);
    }

    public async Task<bool> SaveProjectAsync(string path, CancellationToken cancellationToken = default)
    {
        if (IsBusy) return false;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        projectCancellation = cancellation;
        IsBusy = true; ErrorMessage = ""; StatusText = "正在保存工程…";
        try
        {
            var snapshot = CaptureProject();
            var revision = projectRevision;
            var fullPath = Path.GetFullPath(path);
            if (ProjectRequiresSaveAs && string.Equals(fullPath, ProjectPath, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("此工程来自旧版，请另存为新文件，保留原工程。");
            var saved = await projectStore.SaveArchiveAsync(fullPath, snapshot, cancellation.Token,
                new Progress<string>(message => { if (projectCancellation == cancellation) StatusText = message; }), signalSpaceProbe);
            // Once the replacement commits, cancellation must not report that the file was left untouched.
            ProjectPath = fullPath;
            ProjectRequiresSaveAs = false;
            var savedSignals = saved.Signals;
            if (projectRevision != revision && savedSignals is not null)
                savedSignals = new ProjectSignals(activeProjectSignal, ProjectSignalRecords.Select(current =>
                {
                    var archived = savedSignals.Records.FirstOrDefault(r => r.Record.Id == current.Value.Record.Id);
                    return archived is null ? current.Value : current.Value with { Record = current.Value.Record with { Path = archived.Record.Path }, Sha256 = archived.Sha256 };
                }).ToArray());
            RestoreProjectSignalList(savedSignals);
            if (savedSignals is not null)
            {
                foreach (var entry in savedSignals.Records)
                {
                    var recent = SignalRecords.FirstOrDefault(r => r.Record.Id == entry.Record.Id);
                    if (recent is not null) ReplaceSignalChoice(recent, recent.Record with { Path = entry.Record.Path });
                }
                QueueSignalWorkspaceSave();
            }
            IsDirty = projectRevision != revision;
            RefreshProjectState();
            StatusText = IsDirty ? "已保存操作开始时的工程；后续更改尚未保存。" : $"已保存工程 {ProjectName}，归档 {ProjectSignalRecords.Count} 份信号记录；搬移时一同携带 .data 文件夹。";
            return true;
        }
        catch (OperationCanceledException) { StatusText = "已取消保存，原工程文件保持不变。"; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException)
        { ErrorMessage = "无法保存工程：" + error.Message; StatusText = "保存失败，当前数据和未保存状态保留。"; }
        finally { projectCancellation = null; IsBusy = false; }
        return false;
    }

    public async Task<bool> OpenProjectAsync(string path, CancellationToken cancellationToken = default)
    {
        if (IsBusy) return false;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        projectCancellation = cancellation;
        IsBusy = true; ErrorMessage = ""; StatusText = "正在打开工程…";
        SignalFileReader? activeReader = null;
        try
        {
            var fullPath = Path.GetFullPath(path);
            var loaded = await projectStore.ReadFileWithVersionAsync(fullPath, cancellation.Token);
            var project = loaded.Project;
            SignalAnalysisResult? analysisResult = null;
            if (project.Signals is { } signals)
            {
                foreach (var entry in signals.Records)
                {
                    if (!File.Exists(entry.Record.Path)) continue;
                    StatusText = "正在核对工程信号：" + Path.GetFileName(entry.Record.Path);
                    var verified = await Task.Run(() => ProjectStore.OpenArchivedSignalAsync(entry, cancellation.Token));
                    if (entry.Record.Id == signals.ActiveId) activeReader = verified; else verified.Dispose();
                }
                var active = signals.Records.FirstOrDefault(r => r.Record.Id == signals.ActiveId);
                if (activeReader is not null && active?.Analysis is { } analysis)
                {
                    StatusText = "正在恢复上次信号分析…";
                    analysisResult = await Task.Run(() => new SignalAnalyzer().AnalyzeAsync(activeReader, analysis.Options, cancellation.Token));
                }
            }
            cancellation.Token.ThrowIfCancellationRequested();
            var viewedCommonMethod = CommonMethod.Id;
            var viewedCommonInput = CommonCurrent;
            var viewedCommonMode = CommonModeKey;
            var viewedCommonChannel = CommonChannelId;
            var viewedCommonRange = commonLinkedPlots?.Range;
            var viewedSingleVertical = singleVerticalViews.Capture();
            var viewedCommonVertical = commonVerticalViews.Capture();
            var viewedLocalVertical = sharedLocalVerticalViews.Capture();
            restoringWorkbench = true;
            RestoreProject(project, fullPath);
            suppressProjectSignalTracking = true;
            try
            {
                if (activeReader is not null) { AttachSignal(activeReader); activeReader = null; SelectedTab = 10; }
                if (analysisResult is not null) PublishSignalResult(analysisResult);
                RestoreWorkbenchPosition(project.Workbench);
                singleVerticalViews.Restore(viewedSingleVertical);
                sharedLocalVerticalViews.Restore(viewedLocalVertical);
                // Restoring several methods visits intermediate results; keep the viewing choice only for the same final input.
                if (viewedCommonInput is not null && CommonCurrent is { } restored && viewedCommonMethod == CommonMethod.Id &&
                    viewedCommonInput.Fingerprint == restored.Fingerprint && viewedCommonInput.MinimumHz == restored.MinimumHz && viewedCommonInput.MaximumHz == restored.MaximumHz)
                {
                    CommonModeKey = viewedCommonMode;
                    CommonChannelId = viewedCommonChannel;
                    if (viewedCommonRange is { } range) commonLinkedPlots?.SetRange(range.Low, range.High);
                }
                commonVerticalViews.Restore(viewedCommonVertical);
            }
            finally { suppressProjectSignalTracking = false; restoringWorkbench = false; }
            ProjectRequiresSaveAs = loaded.Version < ProjectStore.FormatVersion;
            RefreshProjectState();
            StatusText = $"已打开工程 {ProjectName}。" + (ProjectSignalRecords.Any(r => !File.Exists(r.FilePath)) ? "部分信号文件缺失，请到工程概览定位；原有分析设置已保留。" : "工程数据与分析设置已恢复。") + (ProjectRequiresSaveAs ? "保存时将另存新版，保留旧文件。" : "");
            return true;
        }
        catch (OperationCanceledException) { StatusText = "已取消打开工程，当前数据保持不变。"; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException)
        { ErrorMessage = "无法打开工程：" + error.Message; StatusText = "打开失败，当前工程和数据保持不变。"; }
        finally { restoringWorkbench = false; Changed(nameof(CommonCurrent)); activeReader?.Dispose(); projectCancellation = null; IsBusy = false; }
        return false;
    }

    public void NewProject()
    {
        if (IsBusy) return;
        RestoreProject(new ModalProject(null, null, null, null, null), null);
        StatusText = "已新建信号测量工程；配置通道后即可采集，也可在工程概览切换至频响与模态。";
    }

    public void CancelProjectOperation() => projectCancellation?.Cancel();

    private void RestoreProject(ModalProject project, string? path)
    {
        restoringProject = true;
        try
        {
            ModalData = project.Cmp;
            ModalRows = ModalData is null ? Array.Empty<ModalParameterRow>() : Array.AsReadOnly(ModalData.Modes.Select((m, i) =>
                new ModalParameterRow(i + 1, m, ModalData.OriginalModes[i])).ToArray());
            foreach (var name in new[] { nameof(ModalData), nameof(HasModalData), nameof(ModalRows), nameof(ModalFileName),
                nameof(ModalSourcePath), nameof(ModalSummary), nameof(ModalUnitSummary) }) Changed(name);
            SelectedMode = project.SelectedModeNumber is { } number ? ModalRows[number - 1] : null;
            measurements.Clear(); measurements.AddRange(project.Measurements); measurementDrafts.Clear(); commonInputDrafts.Clear();
            savedSingleNavigation.Clear();
            foreach (var navigation in project.Workbench?.SingleAnalysis ?? []) savedSingleNavigation.Add(navigation.MeasurementId, navigation);
            RestoreProjectSignalList(project.Signals);
            LoadMeasurement(project.SelectedMeasurement);
            RestoreVoltage(project.VoltageRecord);
            useSharedAdvanced = project.AdvancedSharedModal is not null;
            usePolyreference = project.Polyreference is not null;
            RestoreSharedModal(project.SharedModal);
            RestoreSharedAdvanced(project.AdvancedSharedModal);
            RestoreCmif(project.Cmif);
            matrixConditionsConfirmed = project.Cmif is not null; Changed(nameof(MatrixConditionsConfirmed));
            if (project.Cmif is { } cmif && project.AdvancedSharedModal is null && project.SharedModal is null)
            {
                sharedSource = MultiSources[0]; sharedMinimum = cmif.Input.MinimumHz.ToString("G17",System.Globalization.CultureInfo.InvariantCulture); sharedMaximum = cmif.Input.MaximumHz.ToString("G17",System.Globalization.CultureInfo.InvariantCulture);
                RefreshSharedSelections(reset:true);
                var ids = cmif.Input.Measurements.Select(m => m.Definition.Id).ToHashSet();
                foreach (var selection in SharedSelections) selection.IsSelected = ids.Contains(selection.Id);
                foreach (var name in new[] {nameof(SharedSource),nameof(SharedMinimum),nameof(SharedMaximum)}) Changed(name);
                matrixConditionsConfirmed = true; Changed(nameof(MatrixConditionsConfirmed));
            }
            RefreshCmifDraftState();
            RestorePolyreference(project.Polyreference);
            CommonWorkflowStep = HasCommonCurrent || HasSharedModal ? 2 : 0;
            RestoreAnalysisVersions(project.AnalysisVersions);
            RestoreStructure(project.Structure);
            RestoreSignalSetup(project.SignalSetup);
            SignalSensors = project.SignalSensors; Changed(nameof(SignalSensors)); Changed(nameof(SignalSetupSummary));
            ClearCurrentProjectSignal();
            RestoreWorkbenchDrafts(project.Workbench);
            SetModalWorkflow(project.Measurements.Count > 1 || project.Measurements.Any(m => m.Data.Frf is not null || m.Data.Acquisition?.Entries.Count > 0) || HasModalData || HasSharedModal);
            SelectedTab = Structure.Edges.Count > 0 ? 8 : HasSharedModal || AdvancedSharedModal is not null || Cmif is not null || Polyreference is not null || AnalysisVersions.Count > 0 ? 7 : HasMultiMode || HasSpectralFit || HasFit || AdvancedModal is not null ? 2 : HasSpectra || HasData ? 4 : HasModalData ? 3 : impacts.Count > 0 ? 1 : VoltageRecord is not null ? 5 : 0;
            ProjectPath = path; ProjectRequiresSaveAs = false; IsDirty = false; projectRevision++;
            ErrorMessage = ""; RefreshProjectState();
        }
        finally { restoringProject = false; if (!restoringWorkbench) Changed(nameof(CommonCurrent)); }
    }

    private void RestoreMeasurementData(MeasurementData project)
    {
        // Publish one complete analysis input/result to the viewer, including legacy H1 restoration.
        IsRestoringAnalysisPresentation = true;
        try
        {
            Data = project.Frf; FitResult = project.Fit; CurrentSignalTransfer = project.SignalTransfer;
            Changed(nameof(CurrentSignalTransfer)); Changed(nameof(CanViewSignalTransfer));
            appliedMinimum = project.View?.MinimumHz ?? 0;
            appliedMaximum = project.View?.MaximumHz ?? 0;
            StartFrequency = project.View is null ? "" : appliedMinimum.ToString("G17", CultureInfo.InvariantCulture);
            EndFrequency = project.View is null ? "" : appliedMaximum.ToString("G17", CultureInfo.InvariantCulture);
            selectedCurve = Curves.Single(c => c.Kind == (project.View?.Curve ?? CurveKind.Magnitude));
            foreach (var name in new[] { nameof(Data), nameof(DataRows), nameof(HasData), nameof(FileName), nameof(SourcePath),
                nameof(Summary), nameof(UnitSummary), nameof(TableUnit), nameof(MeasurementStatus), nameof(FitBandLabel), nameof(SelectedCurve) }) Changed(name);
            RestoreAcquisition(project.Acquisition);
            var snapshot = new ModalProject([new Measurement(CurrentMeasurement!, project)], CurrentMeasurement!.Id);
            RestoreSpectra(snapshot);
            RestoreMultiMode(snapshot);
            RestoreAdvanced(project.AdvancedModal, resetWorkspace: true);
            RefreshFitState();
            if (HasData) RebuildPlot(); else Plot = null;
        }
        finally { IsRestoringAnalysisPresentation = false; }
        RestoreAnalysisWorkspace();
    }

    private void MarkProjectChanged()
    {
        if (restoringProject) return;
        InvalidateSharedIfChanged();
        InvalidateAdvancedSharedIfChanged();
        InvalidateCmifIfChanged();
        InvalidatePolyreferenceIfChanged();
        RefreshStructure();
        projectRevision++; IsDirty = true; RefreshProjectState(); RefreshAnalysisVersions();
    }
    private void RefreshProjectState()
    {
        RefreshExportState();
        RefreshSharedSelections();
        foreach (var name in new[] { nameof(ProjectPath), nameof(IsDirty), nameof(ProjectName), nameof(WindowTitle),
            nameof(ProjectLocation), nameof(ProjectState), nameof(ProjectContents), nameof(CanSaveProject), nameof(ProjectRequiresSaveAs), nameof(ProjectSignalSummary) }) Changed(name);
        Changed(nameof(SignalContextState));
        RefreshFrequencyAccess();
    }
}
