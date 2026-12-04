using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using ModalTesting.Core.Models;
using ModalTesting.Core.Acquisition;
using ModalTesting.Acquisition.NiDaqmx;
using ModalTesting.Core.Units;
using ModalTesting.Storage.Formats;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed record CurveOption(CurveKind Kind, string Label);

public sealed partial class MainWindowViewModel : INotifyPropertyChanged
{
    private readonly FrfReader reader = new();
    private bool isBusy;
    private string errorMessage = "", statusText = "就绪；配置通道后开始信号测量，或打开已有记录进行后处理。";
    private string startFrequency = "", endFrequency = "";
    private int selectedTab;
    private CurveOption selectedCurve;
    private PlotModel? plot;
    private double appliedMinimum, appliedMaximum;
    private readonly FrequencyPlotViewport importedFrequencyViewport = new();

    public MainWindowViewModel() : this(new NiDaqmxDeviceProvider()) { }

    public MainWindowViewModel(IVoltageDeviceProvider voltageProvider, ModalTesting.Storage.Signals.ISignalSpaceProbe? signalSpaceProbe = null)
    {
        this.voltageProvider = voltageProvider ?? throw new ArgumentNullException(nameof(voltageProvider));
        this.signalSpaceProbe = signalSpaceProbe ?? new ModalTesting.Storage.Signals.WindowsSignalSpaceProbe();
        selectedCurve = Curves[0];
        ApplyRangeCommand = new RelayCommand(ApplyRange, () => HasData && !IsBusy);
        FullRangeCommand = new RelayCommand(FullRange, () => HasData && !IsBusy);
        ResetZoomCommand = new RelayCommand(importedFrequencyViewport.Reset, () => HasData && !IsBusy);
        FitCommand = new RelayCommand(() => _ = FitCurrentRangeAsync(), () => CanFit);
        ClearFitCommand = new RelayCommand(ClearFit, () => HasFit && !IsBusy);
        InitializeAcquisition();
        InitializeSpectra();
        InitializeVoltage();
        InitializeMultiMode();
        RefreshExportState();
        InitializeAnalysis();
        InitializeMeasurements();
        InitializeSharedModal();
        InitializeSharedAdvanced();
        InitializeCmif();
        InitializePolyreference();
        InitializeAnalysisVersions();
        InitializeStructure();
        InitializeSignals();
        workbenchReady = true;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public FrequencyResponse? Data { get; private set; }
    public IReadOnlyList<FrfSample> DataRows => Data?.Samples ?? Array.Empty<FrfSample>();
    public bool HasData => Data is not null;
    public bool CanImport => !IsBusy;
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);
    public string FileName => Data is null ? "尚无频响数据" : CurrentSignalTransfer is { } transfer
        ? $"{CurrentFrfOrigin} · {transfer.Spectrum.Source.Header.Channels[transfer.Spectrum.Source.ResponseChannel].Name} / {transfer.Spectrum.Source.Header.Channels[transfer.Spectrum.Source.Options.Channel].Name}"
        : Path.GetFileName(Data.Source);
    public string SourcePath => Data?.Source ?? "";
    public string Summary => Data is null ? "导入 FRF 文件，或将计算好的 H1 加入工程。"
        : $"{Data.Samples.Count:N0} 点  ·  {Data.MinimumFrequencyHz:G8} — {Data.MaximumFrequencyHz:G8} Hz";
    public string UnitSummary => Data is null ? "" : CurrentSignalTransfer is not null
        ? "原始 H1：加速度/力 ((m/s²)/N) · 拟合与显示：位移/力 (m/N)，按 −1/(2πf)² 转换。"
        : $"原始单位：{Data.SourceUnit.Symbol}（{UnitOriginLabel(Data.UnitOrigin)}）  ·  显示单位：{Data.SourceUnit.SiSymbol}";
    private static string UnitOriginLabel(UnitOrigin origin) => origin switch
    { UnitOrigin.FileHeader => "文件声明", UnitOrigin.UserSelection => "用户指定", UnitOrigin.Derived => "计算转换", _ => "未知" };
    public string TableUnit => Data?.SourceUnit.SiSymbol ?? "";
    public string MeasurementStatus => $"FRF：{(Data is null ? "未导入" : $"{Data.Samples.Count:N0} 点")}  ·  CMP：{(ModalData is null ? "未导入" : $"{ModalData.Modes.Count} 阶")}";

    public bool IsBusy
    {
        get => isBusy;
        private set { Set(ref isBusy, value); Changed(nameof(CanImport)); Changed(nameof(CanFit)); Changed(nameof(CanSaveProject)); RefreshCommands(); RefreshExportState(); }
    }
    public string ErrorMessage
    {
        get => errorMessage;
        private set { Set(ref errorMessage, value); Changed(nameof(HasError)); }
    }
    public string StatusText { get => statusText; private set => Set(ref statusText, value); }
    public string StartFrequency { get => startFrequency; set => Set(ref startFrequency, value); }
    public string EndFrequency { get => endFrequency; set => Set(ref endFrequency, value); }
    public int SelectedTab { get => selectedTab; set { if (IsModalPage(value)) SetModalWorkflow(true); if (Set(ref selectedTab, value)) { if (value != 8) PauseStructureAnimation(); RefreshStructureCommands(); } } }
    public PlotModel? Plot
    {
        get => plot;
        private set
        {
            importedFrequencyViewport.Attach(value is null ? null : (Data, appliedMinimum, appliedMaximum), value is null ? [] : [value]);
            Set(ref plot, value);
        }
    }
    public CurveOption SelectedCurve
    {
        get => selectedCurve;
        set { if (value is not null && Curves.Contains(value) && Set(ref selectedCurve, value) && HasData) { RebuildPlot(); MarkProjectChanged(); } }
    }
    public IReadOnlyList<CurveOption> Curves { get; } = Array.AsReadOnly(new[]
    {
        new CurveOption(CurveKind.Magnitude, "幅值"), new CurveOption(CurveKind.Phase, "相位"),
        new CurveOption(CurveKind.Real, "实部"), new CurveOption(CurveKind.Imaginary, "虚部")
    });
    public RelayCommand ApplyRangeCommand { get; }
    public RelayCommand FullRangeCommand { get; }
    public RelayCommand ResetZoomCommand { get; }

    public async Task ImportAsync(string path, Func<FrfImport, FrfUnit?> chooseUnit, CancellationToken cancellationToken = default)
    {
        if (IsBusy) return;
        IsBusy = true;
        ErrorMessage = "";
        StatusText = "正在读取 FRF…";
        try
        {
            var import = await reader.ReadFileAsync(path, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var unit = import.HeaderUnit ?? chooseUnit(import);
            if (unit is null)
            {
                StatusText = "已取消导入，当前数据保持不变。";
                return;
            }
            cancellationToken.ThrowIfCancellationRequested();
            // Replace the displayed dataset only after the entire import and unit conversion succeed.
            var response = import.ResolveUnit(unit);
            PrepareFrfImport();
            Data = response; CurrentSignalTransfer = null; Changed(nameof(CanViewSignalTransfer));
            InvalidateMultiMode(MultiModeSource.ImportedFrf);
            RestoreAdvanced(null);
            ClearFit();
            foreach (var property in new[] { nameof(Data), nameof(DataRows), nameof(HasData), nameof(FileName), nameof(SourcePath), nameof(Summary), nameof(UnitSummary), nameof(TableUnit), nameof(MeasurementStatus) })
                Changed(property);
            FullRange();
            ResetImportedAnalysis();
            frequencySource = FrequencySourceKind.ImportedFrf;
            RefreshFrequencyWorkspace();
            SelectedTab = 4;
            MarkProjectChanged();
            StatusText = $"已导入 {FileName}。";
        }
        catch (OperationCanceledException)
        {
            StatusText = "已取消导入，当前数据保持不变。";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            ErrorMessage = $"无法导入“{Path.GetFileName(path)}”：{error.Message}";
            StatusText = HasData ? $"导入失败，仍显示 {FileName}。" : "导入失败，尚无数据。";
        }
        finally { IsBusy = false; }
    }

    private void ApplyRange()
    {
        if (Data is null) return;
        if (!double.TryParse(StartFrequency, NumberStyles.Float, CultureInfo.InvariantCulture, out var minimum) ||
            !double.TryParse(EndFrequency, NumberStyles.Float, CultureInfo.InvariantCulture, out var maximum) ||
            !double.IsFinite(minimum) || !double.IsFinite(maximum) || minimum >= maximum ||
            minimum < Data.MinimumFrequencyHz || maximum > Data.MaximumFrequencyHz)
        {
            ErrorMessage = "请输入数据范围内的起止频率（Hz，小数点为 .），且起始频率小于结束频率。";
            return;
        }
        if (Data.Samples.Count(p => p.FrequencyHz >= minimum && p.FrequencyHz <= maximum) < 2)
        {
            ErrorMessage = "所选频段至少需要包含两个数据点。";
            return;
        }
        var changed = appliedMinimum != minimum || appliedMaximum != maximum;
        appliedMinimum = minimum;
        appliedMaximum = maximum;
        Changed(nameof(FitBandLabel));
        ErrorMessage = "";
        importedFrequencyViewport.Attach(null, []);
        RebuildPlot();
        if (changed) MarkProjectChanged();
        StatusText = $"显示频段：{minimum:G8} — {maximum:G8} Hz；原始数据保留。";
    }

    private void FullRange()
    {
        if (Data is null) return;
        var changed = appliedMinimum != Data.MinimumFrequencyHz || appliedMaximum != Data.MaximumFrequencyHz;
        appliedMinimum = Data.MinimumFrequencyHz;
        appliedMaximum = Data.MaximumFrequencyHz;
        StartFrequency = appliedMinimum.ToString("G17", CultureInfo.InvariantCulture);
        EndFrequency = appliedMaximum.ToString("G17", CultureInfo.InvariantCulture);
        Changed(nameof(FitBandLabel));
        ErrorMessage = "";
        importedFrequencyViewport.Attach(null, []);
        RebuildPlot();
        if (changed) MarkProjectChanged();
        StatusText = "已显示全频段。";
    }

    private void RebuildPlot()
    {
        if (Data is null) return;
        var phase = SelectedCurve.Kind == CurveKind.Phase;
        var unit = phase ? "°" : Data.SourceUnit.SiSymbol;
        var model = new PlotModel
        {
            Title = $"频率响应 · {SelectedCurve.Label}", TitleFontSize = 16,
            DefaultFont = "Microsoft YaHei UI", DefaultFontSize = 12,
            Culture = CultureInfo.InvariantCulture, Background = OxyColors.White,
            PlotAreaBorderColor = OxyColor.Parse("#CFD8E3")
        };
        model.Axes.Add(new LinearAxis
        {
            Position = AxisPosition.Bottom, Title = "频率 (Hz)",
            Minimum = appliedMinimum, Maximum = appliedMaximum,
            AbsoluteMinimum = appliedMinimum, AbsoluteMaximum = appliedMaximum,
            MajorGridlineStyle = LineStyle.Solid, MajorGridlineColor = OxyColor.Parse("#EDF0F5")
        });
        model.Axes.Add(new LinearAxis
        {
            Position = AxisPosition.Left, Title = $"{SelectedCurve.Label} ({unit})",
            Minimum = phase ? -180 : double.NaN, Maximum = phase ? 180 : double.NaN,
            StringFormat = phase ? "0" : "G4",
            MajorGridlineStyle = LineStyle.Solid, MajorGridlineColor = OxyColor.Parse("#EDF0F5")
        });
        var series = new LineSeries
        {
            Title = SelectedCurve.Label, Color = OxyColor.Parse("#2469A8"), StrokeThickness = 1.5,
            CanTrackerInterpolatePoints = false,
            TrackerFormatString = "频率: {2:0.######} Hz\n" + SelectedCurve.Label + ": {4:G8} " + unit
        };
        foreach (var point in Data.Samples)
        {
            if (point.FrequencyHz < appliedMinimum || point.FrequencyHz > appliedMaximum) continue;
            var value = SelectedCurve.Kind switch
            {
                CurveKind.Real => point.Value.Real,
                CurveKind.Imaginary => point.Value.Imaginary,
                CurveKind.Phase => point.PhaseDegrees,
                _ => point.Magnitude
            };
            series.Points.Add(new DataPoint(point.FrequencyHz, value));
        }
        model.Series.Add(series);
        if (FitResult is not null && ReferenceEquals(FitResult.Input, Data))
        {
            var fitSeries = new LineSeries { Title = "拟合", Color = OxyColor.Parse("#D76B16"), StrokeThickness = 2,
                LineStyle = LineStyle.Dash, CanTrackerInterpolatePoints = false,
                TrackerFormatString = "拟合频率: {2:0.######} Hz\n" + SelectedCurve.Label + ": {4:G8} " + unit };
            foreach (var sample in FitResult.Samples)
            {
                if (sample.FrequencyHz < appliedMinimum || sample.FrequencyHz > appliedMaximum) continue;
                var value = SelectedCurve.Kind switch
                {
                    CurveKind.Real => sample.Value.Real,
                    CurveKind.Imaginary => sample.Value.Imaginary,
                    CurveKind.Phase => sample.PhaseDegrees,
                    _ => sample.Magnitude
                };
                fitSeries.Points.Add(new DataPoint(sample.FrequencyHz, value));
            }
            model.Series.Add(fitSeries);
        }
        Plot = model;
    }

    private void RefreshCommands()
    {
        ApplyRangeCommand.Refresh(); FullRangeCommand.Refresh(); ResetZoomCommand.Refresh();
        FitCommand.Refresh(); ClearFitCommand.Refresh();
        RefreshAcquisitionCommands();
        RefreshSpectralCommands();
        RefreshVoltageCommands();
        RefreshMultiCommands();
        RefreshAnalysisCommands();
        RefreshMeasurementCommands();
        RefreshSharedCommands();
        RefreshStructureCommands();
        RefreshSignalCommands();
    }
    private void Changed([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        if (name is nameof(IsBusy) or nameof(AdvancedModal) or nameof(AdvancedSelectionSummary) or nameof(SingleScanPending) or nameof(SingleCandidatePolicyPending) or nameof(AnalysisMethod) or nameof(AnalysisSource))
        { Changed(nameof(CanReviewSingleDuplicates)); Changed(nameof(SingleDuplicateSummary)); }
        if (name is nameof(AdvancedModal) or nameof(AdvancedCandidate) or nameof(CurrentSignalTransfer)) RefreshModalInputDiagnosis();
        if (name is nameof(IsBusy) or nameof(AnalysisMinimum) or nameof(AnalysisMaximum) or nameof(AnalysisMethod) or nameof(AnalysisSource) or nameof(SingleCandidateNoiseConfirmed) or nameof(SingleScanPending) or nameof(SingleCandidatePolicyPending)) NotifyModalInput();
        if (name is nameof(VersionA) or nameof(VersionB)) Changed(nameof(VersionInputComparison));
        if (name is nameof(CurrentSignalTransfer) or nameof(Data)) Changed(nameof(CurrentFrfOrigin));
        if (name is nameof(CurrentSignalTransfer) or nameof(CanViewSignalTransfer) or nameof(Data) or nameof(SelectedMeasurement) or nameof(HasLegacyImpactRecords) or nameof(HasSpectra)) RefreshFrequencyWorkspace();
        if (name is nameof(IsBusy) or nameof(CanAnalyzeSignal)) { Changed(nameof(CanPrepareFrequencyRecord)); Changed(nameof(CanEnterModalFromFrequency)); Changed(nameof(CanOpenFrequencyWorkspace)); Changed(nameof(FrequencyPreparationMessage)); }
        if (name == nameof(IsBusy)) { RefreshFrequencyAccess(); RefreshAnalysisVersions(); }
        if (name == nameof(HasLegacyImpactRecords)) Changed(nameof(ShowLegacyImpactNavigation));
        if (name == nameof(IsBusy)) Changed(nameof(CanManageProjectSignal));
        if (name is nameof(SignalCalibration) or nameof(SelectedSignalChannel) or nameof(SignalRecordTitle))
        { Changed(nameof(SignalRecordedChannelDetails)); Changed(nameof(SignalCalibrationOrigin)); }
        if (name is nameof(SelectedTab) or nameof(IsBusy) or nameof(IsSignalRecording) or nameof(IsSignalProcessing)
            or nameof(SignalCapturePath) or nameof(SignalCaptureState)
            or nameof(SelectedVoltageDevice) or nameof(SignalRecordTitle) or nameof(SignalIntegritySummary))
            RefreshWorkbenchContext();
    }
    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value; Changed(name); return true;
    }
}
