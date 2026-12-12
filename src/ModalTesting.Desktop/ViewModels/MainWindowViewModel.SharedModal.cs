using System.ComponentModel;
using System.Globalization;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Exports;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed class SharedSelection(Guid id, string name, string detail, bool selected, Func<bool> editable, Action changed) : INotifyPropertyChanged
{
    private bool isSelected = selected;
    public Guid Id { get; } = id;
    public string Name { get; } = name;
    public string Detail { get; } = detail;
    public bool IsSelected { get => isSelected; set { if (editable() && isSelected != value) { isSelected = value; PropertyChanged?.Invoke(this, new(nameof(IsSelected))); changed(); } } }
    public event PropertyChangedEventHandler? PropertyChanged;
}
public sealed record SharedModeRow(int Number, SharedMode Mode)
{
    public string Label => $"第 {Number} 阶 · {Mode.FrequencyHz:G7} Hz";
    public double FrequencyHz => Mode.FrequencyHz;
    public double DampingPercent => Mode.DampingPercent;
}
public sealed record SharedShapeRow(string Point, string Direction, double? XMetres, double? YMetres, double? ZMetres,
    double Coefficient, double RelativeComponent, double? ErrorPercent);

public sealed partial class MainWindowViewModel
{
    private bool sharedInitialized, sharedReferenceConfirmed;
    private string sharedMinimum = "95", sharedMaximum = "205", sharedSeeds = "120, 175";
    private MultiSourceOption sharedSource = new(MultiModeSource.ImportedFrf, "当前频响项");
    private SharedModeRow? selectedSharedMode;
    private readonly ModalModeFocus sharedLocalModeFocus = new();
    private MeasurementChoice? selectedSharedPoint;
    private CancellationTokenSource? sharedCancellation;
    private string sharedLocalCurve = "幅值";
    private string? sharedPlotFingerprint;
    private LinkedFrequencyPlots? sharedLocalLinked;
    private readonly ModalVerticalViews sharedLocalVerticalViews = new();
    public string SharedLocalCurve { get => sharedLocalCurve; set { if (PolyCurveChoices.Contains(value) && Set(ref sharedLocalCurve, value)) RebuildSharedCurve(); } }
    public SharedModalResult? SharedModal { get; private set; }
    public bool HasSharedModal => SharedModal is not null;
    public IReadOnlyList<SharedSelection> SharedSelections { get; private set; } = [];
    public IReadOnlyList<SharedModeRow> SharedModes { get; private set; } = [];
    public IReadOnlyList<MeasurementChoice> SharedPoints { get; private set; } = [];
    public MultiSourceOption SharedSource { get => sharedSource; set { if (!IsBusy && value is not null && MultiSources.Contains(value) && Set(ref sharedSource, value)) { SharedReferenceConfirmed = false; RefreshSharedSelections(reset: true); } } }
    public string SharedMinimum { get => sharedMinimum; set { if (!IsBusy && Set(ref sharedMinimum, value)) RefreshCmifDraftState(); } }
    public string SharedMaximum { get => sharedMaximum; set { if (!IsBusy && Set(ref sharedMaximum, value)) RefreshCmifDraftState(); } }
    public string SharedSeeds { get => sharedSeeds; set { if (!IsBusy && Set(ref sharedSeeds, value)) RefreshSharedLocalInput(); } }
    public bool SharedReferenceConfirmed { get => sharedReferenceConfirmed; set { if (!IsBusy && Set(ref sharedReferenceConfirmed, value)) RefreshSharedCommands(); } }
    public bool CanFitShared => !IsBusy && sharedReferenceConfirmed && SharedSelections.Count(p => p.IsSelected) is >= 2 and <= SharedModalInput.MaximumChannels
        && SharedSelections.Where(p => p.IsSelected).All(p => measurements.Any(m => m.Definition.Id == p.Id && HasSharedInput(m)));
    public string SharedSelectionSummary => $"已选择 {SharedSelections.Count(p => p.IsSelected)} / {SharedSelections.Count} 个可用频响项；空白项不参与。" + (UsePolyreference ? "矩阵 pLSCF 需要完整组合和相同频率网格，最多 8 个参考、32 个响应；标定、相位与结构状态须一致。" : "单参考方法需要 2—32 项、同一固定激励参考及相同频率网格。" + (UseSharedAdvanced ? "共享极点支持不同响应轴。" : "局部共同拟合需要同一响应轴。"));
    public string SharedSummary => SharedModal is not { } r ? "尚无共同模态结果。" : $"已完成结果：{r.Input.Channels.Count} 个测点 · {r.Modes.Count} 阶共同模态 · {(r.Input.Source == MultiModeSource.ImportedFrf ? "位移/力 FRF" : "敲击 H1")} · 总复数误差 {r.RelativeErrorPercent:G5}% · 频段 {r.Input.MinimumHz:G8}—{r.Input.MaximumHz:G8} Hz";
    public string SharedQuality => SharedModal is not { } r ? "" : (r.Warnings.Count == 0 ? "当前重构误差检查通过，仍需复核频段、阶数和参考条件。" : string.Join("\n", r.Warnings))
        + "\n相位、标定与结构状态一致性依赖测量声明，不能仅从文件自动证实。"
        + (r.Input.Source == MultiModeSource.ImportedFrf ? "\n" + string.Join("\n", measurements.Where(m => r.Input.Channels.Any(c => c.Definition.Id == m.Definition.Id)).SelectMany(m => m.Data.SignalTransfer?.Spectrum.Warnings ?? []).Distinct()) : "");
    public string SharedShapeNote => SharedModal is not { } r || selectedSharedMode is null ? "" : $"正 {r.Input.ResponseAxis} 方向；每阶最大绝对分量为 1，整体符号由最大分量点固定为正。锚点：{r.Input.Channels.Single(c => c.Definition.Id == r.Shapes[selectedSharedMode.Number - 1].AnchorMeasurementId).Definition.Response.Code}。仅为本次所选测点的相对实振型分量。";
    public SharedModeRow? SelectedSharedMode
    {
        get => selectedSharedMode;
        set
        {
            if (value is null || !SharedModes.Contains(value) || !Set(ref selectedSharedMode, value)) return;
            sharedLocalModeFocus.Select(SharedModal?.Input.Fingerprint, SharedModes.Select(SharedModeKey), SharedModeKey(value));
            RebuildSharedPlots(rebuildCurves: false);
        }
    }
    private static string SharedModeKey(SharedModeRow row) => row.Number.ToString(CultureInfo.InvariantCulture);
    public MeasurementChoice? SelectedSharedPoint { get => selectedSharedPoint; set { if (value is not null && SharedPoints.Contains(value) && Set(ref selectedSharedPoint, value)) RebuildSharedCurve(); } }
    public IReadOnlyList<SharedShapeRow> SharedShapeRows { get; private set; } = [];
    public PlotModel? SharedShapePlot { get; private set; }
    public PlotModel? SharedFitPlot { get; private set; }
    public PlotModel? SharedResidualPlot { get; private set; }
    public RelayCommand FitSharedCommand { get; private set; } = null!;
    public RelayCommand ClearSharedCommand { get; private set; } = null!;
    public RelayCommand ExportSharedCommand { get; private set; } = null!;
    public RelayCommand ExportSharedShapesCommand { get; private set; } = null!;
    public RelayCommand ResetSharedLocalZoomCommand { get; private set; } = null!;
    public RelayCommand SelectAllSharedCommand { get; private set; } = null!;
    private void InitializeSharedModal()
    {
        sharedSource = MultiSources[0];
        FitSharedCommand = new(() => _ = FitSharedAsync(), () => CanFitShared && SharedLocalInputError.Length == 0);
        ClearSharedCommand = new(() => { SharedModal = null; RefreshSharedResult(); MarkProjectChanged(); }, () => !IsBusy && HasSharedModal);
        ExportSharedCommand = new(() => PrepareSharedExport(), () => !IsBusy && HasSharedModal);
        ExportSharedShapesCommand = new(() => PrepareSharedExport(ExportContent.Shapes), () => !IsBusy && HasSharedModal);
        ResetSharedLocalZoomCommand = new(() => { sharedLocalVerticalViews.Reset(); sharedLocalLinked?.Reset(); }, () => sharedLocalLinked is not null);
        SelectAllSharedCommand = new(() => { foreach (var item in SharedSelections) item.IsSelected = true; }, () => !IsBusy);
        sharedInitialized = true; RefreshSharedSelections(reset: true); RefreshSharedResult();
    }
    internal bool PrepareSharedExport(ExportContent content = ExportContent.Parameters)
    {
        if (IsBusy || !HasSharedModal) return false;
        SelectedExportSource = ExportSources.Single(s => s.Kind == ExportSource.SharedModes);
        SelectedExportContent = ExportContents.Single(c => c.Kind == content);
        ShowExportDiagnostics = false; SelectedTab = 6; return true;
    }
    public async Task FitSharedAsync(CancellationToken token = default)
    {
        if (IsBusy) return;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token); sharedCancellation = cancel;
        try
        {
            cancel.Token.ThrowIfCancellationRequested();
            var input = CreateSharedLocalInput(CaptureProject().Measurements);
            IsBusy = true; ErrorMessage = ""; StatusText = "正在共同拟合所有选中测点，可取消…";
            var result = await new SharedModeFitter().FitAsync(input, cancel.Token); cancel.Token.ThrowIfCancellationRequested();
            SharedModal = result; RefreshSharedResult(); MarkProjectChanged(); CommonWorkflowStep = 2; SelectedTab = 7;
            StatusText = "共同拟合完成，频率/阻尼由所有选中测点共同确定；请复核相对振型与逐点重构。";
        }
        catch (OperationCanceledException) { StatusText = "已取消共同拟合，已有有效结果保留。"; }
        catch (Exception error) when (error is ArgumentException or FormatException or OverflowException)
        { ErrorMessage = "无法共同拟合：" + error.Message; StatusText = "共同拟合未完成，已有有效结果保留。"; }
        finally { sharedCancellation = null; IsBusy = false; }
    }
    public void CancelSharedModal() => sharedCancellation?.Cancel();
    private void RefreshSharedSelections(bool reset = false)
    {
        if (!sharedInitialized) return;
        var old = SharedSelections.ToDictionary(p => p.Id, p => p.IsSelected);
        SharedSelections = measurements.Where(HasSharedInput).Select(m => new SharedSelection(m.Definition.Id, m.Definition.Name,
            $"{SharedInputOrigin(m)} · {PointText(m.Definition.Excitation)} → {PointText(m.Definition.Response)}",
            reset ? UsePolyreference && Polyreference is not null ? Polyreference.Scan.Input.Measurements.Any(c => c.Definition.Id == m.Definition.Id) : UseSharedAdvanced && AdvancedSharedModal is not null ? AdvancedSharedModal.Input.Channels.Any(c=>c.Definition.Id==m.Definition.Id) : SharedModal is null || SharedModal.Input.Channels.Any(c => c.Definition.Id == m.Definition.Id) : old.GetValueOrDefault(m.Definition.Id),
            () => !IsBusy, () => { SharedReferenceConfirmed = false; matrixConditionsConfirmed = false; Changed(nameof(MatrixConditionsConfirmed)); RefreshSharedCommands(); })).ToArray();
        Changed(nameof(SharedSources)); Changed(nameof(SharedSelections)); RefreshSharedCommands();
    }
    private void RestoreSharedModal(SharedModalResult? result)
    {
        sharedLocalSearch = result?.Input.SearchSettings; Changed(nameof(SharedLocalBoundsSummary));
        SharedModal = result; sharedReferenceConfirmed = result is not null;
        sharedSource = MultiSources.Single(s => s.Kind == (result?.Input.Source ?? MultiModeSource.ImportedFrf));
        sharedMinimum = result?.Input.MinimumHz.ToString("G17", CultureInfo.InvariantCulture) ?? "95";
        sharedMaximum = result?.Input.MaximumHz.ToString("G17", CultureInfo.InvariantCulture) ?? "205";
        sharedSeeds = result is null ? "120, 175" : string.Join(", ", result.Input.InitialFrequencies.Select(v => v.ToString("G17", CultureInfo.InvariantCulture)));
        foreach (var name in new[] { nameof(SharedSource), nameof(SharedReferenceConfirmed), nameof(SharedMinimum), nameof(SharedMaximum), nameof(SharedSeeds) }) Changed(name);
        RefreshSharedSelections(reset: true); RefreshSharedResult();
    }
    private void InvalidateSharedIfChanged()
    {
        if (SharedModal is null || restoringProject) return;
        foreach (var c in SharedModal.Input.Channels)
        {
            var stored = measurements.SingleOrDefault(m => m.Definition.Id == c.Definition.Id);
            var current = CurrentMeasurement?.Id == c.Definition.Id;
            var definition = current ? CurrentMeasurement : stored?.Definition;
            var valid = definition is not null && definition.Name == c.Definition.Name && definition.Response == c.Definition.Response && definition.Excitation == c.Definition.Excitation &&
                (SharedModal.Input.Source == MultiModeSource.ImportedFrf ? ReferenceEquals(current ? Data : stored?.Data.Frf, c.Response) : ReferenceEquals(current ? spectra : stored?.Data.Spectra, c.SpectralInput!.Spectrum));
            if (!valid)
            {
                InvalidateCommonInputConfirmation(0); SharedModal = null; RefreshSharedResult(); return;
            }
        }
    }
    private void RefreshSharedResult()
    {
        if (!sharedInitialized) return;
        var pointId = selectedSharedPoint?.Id;
        SharedModes = SharedModal?.Modes.Select((m, i) => new SharedModeRow(i + 1, m)).ToArray() ?? [];
        SharedPoints = SharedModal?.Input.Channels.Select(c => new MeasurementChoice(c.Definition.Id, c.Definition.Name)).ToArray() ?? [];
        var modeKey = sharedLocalModeFocus.Resolve(SharedModal?.Input.Fingerprint, SharedModes.Select(SharedModeKey));
        selectedSharedMode = SharedModes.FirstOrDefault(m => SharedModeKey(m) == modeKey);
        selectedSharedPoint = SharedPoints.FirstOrDefault(p => p.Id == pointId) ?? SharedPoints.FirstOrDefault();
        foreach (var name in new[] { nameof(SharedModal), nameof(HasSharedModal), nameof(SharedModes), nameof(SharedPoints), nameof(SelectedSharedMode), nameof(SelectedSharedPoint), nameof(SharedSummary), nameof(SharedQuality) }) Changed(name);
        RebuildSharedPlots(); RefreshSharedCommands(); RefreshExportState();
    }
    private void RefreshSharedCommands()
    {
        if (!sharedInitialized) return;
        RefreshLocalFitDraftState();
        Changed(nameof(CanFitShared)); Changed(nameof(SharedSelectionSummary));
        FitSharedCommand.Refresh(); ClearSharedCommand.Refresh(); ExportSharedCommand.Refresh(); ExportSharedShapesCommand.Refresh(); SelectAllSharedCommand.Refresh(); RefreshSharedAdvancedCommands(); RefreshMatrixPreview();
    }
    private void RebuildSharedPlots(bool rebuildCurves = true)
    {
        SharedShapeRows = []; SharedShapePlot = null;
        if (SharedModal is { } r && selectedSharedMode is { } mode)
        {
            var j = mode.Number - 1;
            SharedShapeRows = r.Input.Channels.Select((c, i) => new SharedShapeRow(c.Definition.Response.Code, PointText(c.Definition.Response),
                c.Definition.Response.XMetres, c.Definition.Response.YMetres, c.Definition.Response.ZMetres,
                r.Channels[i].Coefficients[j], r.Shapes[j].Components[i], r.Channels[i].RelativeErrorPercent)).ToArray();
            var shape = new PlotModel { Title = "相对振型分量 · " + mode.Label, TitleFontSize = 15, DefaultFont = "Microsoft YaHei UI", Background = OxyColors.White };
            var axis = new CategoryAxis { Position = AxisPosition.Bottom, Title = "响应测点（按所选测量顺序，不代表结构连线）" };
            foreach (var row in SharedShapeRows) axis.Labels.Add(row.Point);
            shape.Axes.Add(axis); shape.Axes.Add(new LinearAxis { Position = AxisPosition.Left, Title = "正 " + r.Input.ResponseAxis + " 分量（无量纲）", Minimum = -1.15, Maximum = 1.15 });
            var stems = new StemSeries { Color = OxyColor.Parse("#2469A8"), MarkerType = MarkerType.Circle };
            for (var i = 0; i < SharedShapeRows.Count; i++) stems.Points.Add(new(i, SharedShapeRows[i].RelativeComponent));
            shape.Series.Add(stems); SharedShapePlot = shape;
        }
        if (rebuildCurves) RebuildSharedCurve();
        else foreach (var plot in new[] { SharedFitPlot, SharedResidualPlot }.OfType<PlotModel>())
            ModalResultPlots.MarkMode(plot, selectedSharedMode is { } row ? LocalSharedPresentation.Mode(row) : null);
        RefreshStructure();
        foreach (var name in new[] { nameof(SharedShapeRows), nameof(SharedShapeNote), nameof(SharedShapePlot) }) Changed(name);
    }
    private void RebuildSharedCurve()
    {
        var range = SharedModal?.Input.Fingerprint == sharedPlotFingerprint ? sharedLocalLinked?.Range : null;
        sharedLocalVerticalViews.BeginUpdate(SharedModal is { } current ? (current.Input.Fingerprint, current.Input.MinimumHz, current.Input.MaximumHz) : null);
        sharedLocalLinked?.Dispose(); sharedLocalLinked = null;
        sharedPlotFingerprint = SharedModal?.Input.Fingerprint;
        SharedFitPlot = SharedResidualPlot = null;
        if (SharedModal is { } r && selectedSharedMode is { } mode && selectedSharedPoint is { } point)
        {
            var index = r.Input.Channels.ToList().FindIndex(c => c.Definition.Id == point.Id);
            var snapshot = LocalSharedPresentation.CreateSnapshot(r);
            var selected = LocalSharedPresentation.Mode(mode);
            SharedFitPlot = ModalResultPlots.Create(snapshot, snapshot.Channels[index], SharedLocalCurve, selected);
            SharedResidualPlot = ModalResultPlots.Create(snapshot, snapshot.Channels[index], SharedLocalCurve, selected, residual: true);
            sharedLocalVerticalViews.Attach(point.Id, SharedLocalCurve, SharedFitPlot);
            sharedLocalVerticalViews.Attach(point.Id, "残差幅值", SharedResidualPlot);
            sharedLocalLinked = new([SharedFitPlot, SharedResidualPlot], r.Input.MinimumHz, r.Input.MaximumHz);
            if (range is { } limits) sharedLocalLinked.SetRange(limits.Low, limits.High);
        }
        ResetSharedLocalZoomCommand?.Refresh();
        foreach (var name in new[] { nameof(SharedFitPlot), nameof(SharedResidualPlot) }) Changed(name);
    }
}
