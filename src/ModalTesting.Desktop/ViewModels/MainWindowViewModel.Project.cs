using System.Globalization;
using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Core.Acquisition;
using ModalTesting.Storage.Projects;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private readonly ProjectStore projectStore = new();
    private bool restoringProject;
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
    public string ProjectContents => $"工程共 {Measurements.Count} 个测量项。当前项：FRF {(HasData ? Data!.Samples.Count + " 点" : "无")}；导入 FRF 拟合：{(HasFit ? "1 个局部结果" : "无")}；敲击记录：{impacts.Count} 条；谱分析：{(spectra is null ? "无" : spectra.AverageCount + " 次平均")}；敲击拟合：{(HasSpectralFit ? "1 个局部结果" : "无")}；多模态拟合：{(MultiMode is null ? "无" : MultiMode.Fit.Modes.Count + " 阶")}。工程公共内容：结构连线 {Structure.Edges.Count} 条；共同模态 {(SharedModal is null ? "无" : SharedModal.Input.Channels.Count + " 点 / " + SharedModal.Modes.Count + " 阶")}；CMP {(HasModalData ? ModalData!.Modes.Count + " 阶" : "无")}；硬件电压：{(VoltageRecord is null ? "无" : VoltageRecord.Samples.Count + " 点/通道")}。";

    public ModalProject CaptureProject()
    {
        CommitCurrentMeasurement();
        return new ModalProject(measurements, CurrentMeasurement!.Id, ModalData, SelectedMode?.Number, VoltageRecord, SharedModal, Structure, SignalCaptureSetup);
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
            await projectStore.SaveFileAsync(fullPath, snapshot, cancellation.Token);
            // Once the replacement commits, cancellation must not report that the file was left untouched.
            ProjectPath = fullPath;
            ProjectRequiresSaveAs = false;
            IsDirty = projectRevision != revision;
            RefreshProjectState();
            StatusText = IsDirty ? "已保存操作开始时的工程；后续更改尚未保存。" : $"已保存工程 {ProjectName}。";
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
        try
        {
            var fullPath = Path.GetFullPath(path);
            var loaded = await projectStore.ReadFileWithVersionAsync(fullPath, cancellation.Token);
            var project = loaded.Project;
            if (project.SignalSetup is { Channels.Count: not 2 })
                throw new NotSupportedException("当前采集界面支持两个通道；此工程的通道配置数量不受支持，当前工程未改变。");
            cancellation.Token.ThrowIfCancellationRequested();
            RestoreProject(project, fullPath);
            ProjectRequiresSaveAs = loaded.Version < ProjectStore.FormatVersion;
            RefreshProjectState();
            StatusText = $"已打开工程 {ProjectName}，数据来自工程内保存的副本。" + (ProjectRequiresSaveAs ? "保存时将另存新版，保留旧文件。" : "");
            return true;
        }
        catch (OperationCanceledException) { StatusText = "已取消打开工程，当前数据保持不变。"; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException)
        { ErrorMessage = "无法打开工程：" + error.Message; StatusText = "打开失败，当前工程和数据保持不变。"; }
        finally { projectCancellation = null; IsBusy = false; }
        return false;
    }

    public void NewProject()
    {
        if (IsBusy) return;
        RestoreProject(new ModalProject(null, null, null, null, null), null);
        StatusText = "已新建工程，可导入 FRF 或 CMP。";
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
            measurements.Clear(); measurements.AddRange(project.Measurements); measurementDrafts.Clear();
            LoadMeasurement(project.SelectedMeasurement);
            RestoreVoltage(project.VoltageRecord);
            RestoreSharedModal(project.SharedModal);
            RestoreStructure(project.Structure);
            RestoreSignalSetup(project.SignalSetup);
            SelectedTab = Structure.Edges.Count > 0 ? 8 : HasSharedModal ? 7 : HasMultiMode || HasSpectralFit || HasFit ? 2 : HasSpectra ? 4 : HasData ? 2 : HasModalData ? 3 : impacts.Count > 0 ? 1 : VoltageRecord is not null ? 5 : 0;
            ProjectPath = path; ProjectRequiresSaveAs = false; IsDirty = false; projectRevision++;
            ErrorMessage = ""; RefreshProjectState();
        }
        finally { restoringProject = false; }
    }

    private void RestoreMeasurementData(MeasurementData project)
    {
        Data = project.Frf; FitResult = project.Fit;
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
        RefreshFitState();
        if (HasData) RebuildPlot(); else Plot = null;
        RestoreAnalysisWorkspace();
    }

    private void MarkProjectChanged()
    {
        if (restoringProject) return;
        InvalidateSharedIfChanged();
        RefreshStructure();
        projectRevision++; IsDirty = true; RefreshProjectState();
    }
    private void RefreshProjectState()
    {
        RefreshExportState();
        foreach (var name in new[] { nameof(ProjectPath), nameof(IsDirty), nameof(ProjectName), nameof(WindowTitle),
            nameof(ProjectLocation), nameof(ProjectState), nameof(ProjectContents), nameof(CanSaveProject), nameof(ProjectRequiresSaveAs) }) Changed(name);
    }
}
