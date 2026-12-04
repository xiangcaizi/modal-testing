using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using ModalTesting.Acquisition.Signals;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;
using ModalTesting.Storage.Signals;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed record SignalStatisticRow(string Name, IFormattable RawValue, string Unit, string Format = "G9")
{
    public string Value => RawValue.ToString(Format, CultureInfo.InvariantCulture);
    public double SortValue => Convert.ToDouble(RawValue, CultureInfo.InvariantCulture);
}
public sealed record SignalWindowChoice(SignalWindow Kind, string Label);
public sealed record SignalCurveChoice(int Kind, string Label);
public sealed record SignalChannelChoice(int Index, string Label);

public sealed partial class MainWindowViewModel
{
    private SignalFileReader? signalReader;
    private CancellationTokenSource? signalCancellation;
    private bool signalRecording;
    private long signalGeneration, signalWritten;
    private double signalLiveRate;
    private string signalStatus = "选择记录位置后开始；停止会完成保存。原始信号存为 .mtsignal，保存工程时归档到同名数据文件夹。";
    private string signalStart = "0", signalEnd = "1", signalLength = "4096";
    private int signalChannel, signalOverlap = 50;
    private bool signalRemoveMean = true;
    private SignalWindowChoice signalWindow = new(Core.Signals.SignalWindow.Hann, "Hann（周期窗）");
    private SignalCurveChoice signalCurve = new(0, "FFT 幅值");
    private readonly FrequencyPlotViewport signalSpectrumViewport = new();
    public ObservableCollection<SignalRecordChoice> SignalRecords { get; } = [];
    public IReadOnlyList<SignalWindowChoice> SignalWindows { get; } = [new(Core.Signals.SignalWindow.Hann, "Hann（周期窗）"), new(Core.Signals.SignalWindow.Rectangular, "矩形窗")];
    public IReadOnlyList<int> SignalOverlaps { get; } = [0, 50, 75];
    public IReadOnlyList<SignalCurveChoice> SignalCurves { get; } = [new(0, "FFT 幅值"), new(1, "功率谱"), new(2, "功率谱密度")];
    public IReadOnlyList<SignalChannelChoice> SignalChannels => signalReader?.Header.Channels.Select((c, i) => new SignalChannelChoice(i, c.Name + " · " + c.PhysicalChannel)).ToArray() ?? [];
    public bool IsSignalRecording => signalRecording;
    public bool CanStartSignalRecording => !IsBusy && SelectedVoltageDevice?.Capabilities.Supported == true && LiveImpactSetupError.Length == 0;
    public bool HasSignalRecording => signalReader is not null;
    public bool CanAnalyzeSignal => !IsBusy && signalReader is { SampleCount: >= 256 } && SignalParametersValid;
    public bool CanExportSignal => !IsBusy && SignalResult is not null;
    public bool CanCancelSignalProcessing => signalCancellation is not null && !signalRecording && !signalCancelRequested;
    public string SignalStatus { get => signalStatus; private set => Set(ref signalStatus, value); }
    public string SignalLiveSummary => $"已记录 {signalWritten:N0} 点/通道 · {(signalLiveRate > 0 ? signalWritten / signalLiveRate : 0):F2} s · 文件 {FormatSignalBytes(signalStorage?.FileBytes ?? 0)}";
    public string SignalRecordTitle => signalReader is null ? "尚未打开记录" :
        ProjectSignalRecords.FirstOrDefault(r => r.Value.Record.Id == signalReader.Header.Id)?.Value.Name is { Length: > 0 } name ? name : Path.GetFileName(signalReader.FilePath);
    public string SignalRecordSummary => signalReader is not { } r ? "打开 .mtsignal 记录，无需连接采集卡。"
        : $"{Path.GetFileName(r.FilePath)}\n{(r.Header.Origin == SignalOrigin.Simulation ? "模拟数据（非实测）" : "硬件原始电压")} · {r.Header.Device} · {r.Header.SerialNumber}\n" +
          $"实际 {r.Header.ActualRateHz:G9} Hz · {r.SampleCount:N0} 点/通道 · {r.DurationSeconds:G7} s · {CompletionText(r.Footer.Completion)}";
    public string SignalIntegrity => signalReader is not { } r ? "原始记录不会被后处理修改。"
        : (r.Header.Origin == SignalOrigin.Simulation ? "模拟数据（非实测） · " : "硬件电压记录 · ") +
          (r.Footer.Completion == SignalCompletion.Interrupted ? "记录已中断：" + r.Footer.Message + " 只分析完整、连续且校验通过的部分。"
        : "采样块校验通过；原始数据保持 V，灵敏度换算只应用于后处理结果。");
    public string SignalFilePath => signalReader?.FilePath ?? "";
    public bool IsSignalInterrupted => signalReader?.Footer.Completion == SignalCompletion.Interrupted;
    public string SignalIntegritySummary => signalReader is not { } r ? "尚未打开记录"
        : (r.Header.Origin == SignalOrigin.Simulation ? "演示 · 非实测" : "硬件信号") + (IsSignalInterrupted ? " · 中断记录" : " · 校验通过");
    public string SignalStartSeconds { get => signalStart; set { if (!IsBusy && Set(ref signalStart, value)) InvalidateSignalResult(); } }
    public string SignalEndSeconds { get => signalEnd; set { if (!IsBusy && Set(ref signalEnd, value)) InvalidateSignalResult(); } }
    public string SignalSegmentLength { get => signalLength; set { if (!IsBusy && Set(ref signalLength, value)) InvalidateSignalResult(); } }
    public int SelectedSignalChannel { get => signalChannel; set { if (!IsBusy && value >= 0 && value < (signalReader?.Header.Channels.Count ?? 2) && Set(ref signalChannel, value)) { Changed(nameof(SignalCalibration)); InvalidateSignalResult(); } } }
    public int SignalOverlap { get => signalOverlap; set { if (!IsBusy && SignalOverlaps.Contains(value) && Set(ref signalOverlap, value)) InvalidateSignalResult(); } }
    public bool SignalRemoveMean { get => signalRemoveMean; set { if (!IsBusy && Set(ref signalRemoveMean, value)) InvalidateSignalResult(); } }
    public SignalWindowChoice SignalWindow { get => signalWindow; set { if (!IsBusy && value is not null && SignalWindows.Contains(value) && Set(ref signalWindow, value)) InvalidateSignalResult(); } }
    public SignalCurveChoice SignalCurve { get => signalCurve; set { if (value is not null && SignalCurves.Contains(value) && Set(ref signalCurve, value)) { RebuildSignalSpectrum(); CaptureSignalDraft(); } } }
    public SignalAnalysisResult? SignalResult { get; private set; }
    public PlotModel? SignalLivePlot { get; private set; }
    public PlotModel? SignalTimePlot { get; private set; }
    public PlotModel? SignalSpectrumPlot { get; private set; }
    public IReadOnlyList<SignalStatisticRow> SignalStatistics { get; private set; } = [];
    public string SignalAnalysisSummary => SignalResult is not { } r ? "待计算 · 设置或恢复参数后点击计算。时间段采用 [起点, 终点)，按实际采样率定位到样本。"
        : $"{r.Options.SampleCount:N0} 点统计 · FFT 为选段起始 {r.Options.SegmentLength} 点（峰值幅值） · Δf = {r.Header.ActualRateHz / r.Options.SegmentLength:G6} Hz\n" +
          $"功率谱 / PSD：{r.AverageCount:N0} 次 Welch 平均，尾部 {r.UnusedTailSamples} 点未参与谱平均；统计量来自未加窗的完整选段。\n" +
          $"结果单位：{r.Options.CalibrationForChannel().UnitLabel()}" + (r.Options.CalibrationForChannel().Kind == SignalSensorKind.Voltage ? "（原始电压）。" : $"；按 {r.Options.CalibrationForChannel().Sensitivity:G9} {r.Options.CalibrationForChannel().SensitivityLabel()} 换算。");
    public RelayCommand StopSignalCommand { get; private set; } = null!;
    public RelayCommand AnalyzeSignalCommand { get; private set; } = null!;
    public RelayCommand OpenSelectedSignalCommand { get; private set; } = null!;
    public RelayCommand FullSignalRangeCommand { get; private set; } = null!;
    public RelayCommand ResetSignalZoomCommand { get; private set; } = null!;

    private void InitializeSignals()
    {
        InitializeLiveImpacts();
        RestoreSignalCalibrations(null);
        InitializeSignalInspection();
        InitializeSignalReadings();
        signalWindow = SignalWindows[0]; signalCurve = SignalCurves[0];
        StopSignalCommand = new(StopSignalOperation, () => signalCancellation is not null && signalRecording && !signalEnding);
        AnalyzeSignalCommand = new(() => _ = AnalyzeSignalAsync(), () => CanAnalyzeSignal);
        OpenSelectedSignalCommand = new(() => { if (SelectedSignalRecord is { } record) _ = OpenSignalAsync(record.Path, record.Record); }, () => CanManageSignalRecord);
        FullSignalRangeCommand = new(() => SelectSignalRange(0, signalReader!.DurationSeconds), () => !IsBusy && HasSignalRecording);
        ResetSignalZoomCommand = new(() =>
        {
            SignalTimePlot?.ResetAllAxes();
            if (signalReader is not null && SignalTimePlot is not null)
                SignalTimePlot.Axes.Single(a => a.Position == AxisPosition.Bottom).Zoom(0, signalReader.DurationSeconds);
            SignalTimePlot?.InvalidatePlot(false); signalSpectrumViewport.Reset();
        }, () => !IsBusy && HasSignalRecording);
    }
    private void RefreshSignalCommands()
    {
        NotifyLiveImpacts();
        RefreshBackgroundAccess();
        Changed(nameof(CanViewSignalTransfer));
        Changed(nameof(CanRestoreSignalCalibration));
        foreach (var name in new[] { nameof(CanStartSignalRecording), nameof(CanAnalyzeSignal), nameof(CanExportSignal), nameof(CanSaveSignalRecipe), nameof(CanManageSignalRecord), nameof(HasSignalRecording), nameof(CanCancelSignalProcessing), nameof(CanInspectSignal), nameof(CanReadSignal), nameof(CanLocateSignalOverload) }) Changed(name);
        LocateSignalOverloadCommand?.Refresh();
        Changed(nameof(ShowAddCurrentSignalToProject)); Changed(nameof(SignalProjectMembership));
        StopSignalCommand?.Refresh(); AnalyzeSignalCommand?.Refresh(); OpenSelectedSignalCommand?.Refresh(); FullSignalRangeCommand?.Refresh(); ResetSignalZoomCommand?.Refresh();
        UseVisibleSignalRangeCommand?.Refresh(); FocusSignalRangeCommand?.Refresh();
        NotifyRegionEditing();
    }
    public void StopSignalOperation()
    {
        if (signalRecording)
        {
            signalEnding = true; SignalCaptureState = "正在结束保存";
            SignalStatus = "正在停止采集并完成已有数据保存，请稍候。"; StatusText = SignalStatus; StopSignalCommand.Refresh();
        }
        if (signalProcessing) { signalCancelRequested = true; NotifySignalProgress(); }
        signalCancellation?.Cancel();
    }
    public void DisposeSignals() { ReleaseSignalReader(); DisposeSignalWorkspace(); }
    private static string CompletionText(SignalCompletion value) => value switch { SignalCompletion.Stopped => "手动停止，已保存", SignalCompletion.SourceEnded => "数据源结束，已保存", _ => "中断记录" };

    public async Task StartSignalRecordingAsync(string path)
    {
        if (!CanStartSignalRecording) return;
        var setup = SignalCaptureSetup;
        var inputs = ResolveSignalInputs();
        VoltageCaptureSettings? settings = null;
        LiveImpactCaptureSettings? liveSettings = null;
        double rate;
        try
        {
            path = Path.GetFullPath(path);
            rate = double.Parse(VoltageRate, CultureInfo.InvariantCulture);
            if (!VoltageCaptureSettings.ValidRate(rate)) throw new ArgumentException("请求采样率须在 1000—102400 Hz 内。");
            if (inputs.Any(string.IsNullOrWhiteSpace) || inputs.Distinct(StringComparer.OrdinalIgnoreCase).Count() != inputs.Length)
                throw new ArgumentException("请在“通道与传感器”中为每个通道选择不同的物理输入；设备或数据源改变后需重新绑定。");
            settings = new(SelectedVoltageDevice!.Name, inputs.Select((p, i) => new VoltageInput(p,
                setup.Channels[i].Input?.Coupling ?? InputCoupling.DC, rangeVolts: SelectedVoltageDevice.Capabilities.InputRangeVolts,
                excitationAmps: setup.Channels[i].Input?.ExcitationAmps ?? 0)).ToArray(), rate, 4096);
            SelectedVoltageDevice.Capabilities.Validate(settings);
            if (IsLiveImpactMode)
            {
                liveSettings = liveImpactDraft.Parse();
                var (reference, _) = liveSettings.Channels(setup);
                if (liveSettings.Quality.TriggerNewtons >= settings.Inputs[reference].RangeVolts * setup.Channels[reference].Sensor!.Calibration.ScalePerVolt())
                    throw new ArgumentException("力触发阈值必须小于参考通道的量程。");
                if (ProjectSignalRecords.Count >= ProjectSignals.MaximumRecords) throw new ArgumentException("工程记录已达上限，请新建工程后开始测试。");
            }
            if (File.Exists(path)) throw new IOException("此记录已存在，请选择新的文件名；连续采集不会覆盖原始记录。");
        }
        catch (Exception e) when (IsSignalError(e)) { ErrorMessage = e.Message; return; }
        using var stop = new CancellationTokenSource(); signalCancellation = stop;
        var generation = ++signalGeneration;
        ResetIepeDiagnostics();
        signalRecording = true; signalEnding = false; signalStorage = null; signalWritten = 0; signalLiveRate = 0; SignalLivePlot = null; lastCapturePreview = null;
        liveImpactProgress = null; activeLiveImpacts = null;
        signalLiveChannelNames = setup.Channels.Select(c => c.Name).ToArray(); NotifySignalPreviewGroups();
        SignalCapturePath = Path.GetFullPath(path); SignalCaptureState = "正在检查保存位置"; NotifySignalStorage();
        IsBusy = true; ErrorMessage = ""; SelectedTab = 9;
        Changed(nameof(IsSignalRecording)); Changed(nameof(SignalLivePlot)); Changed(nameof(SignalLiveSummary)); Changed(nameof(DeviceStatus));
        SignalStatus = "正在检查保存位置的可用空间与写入权限…";
        StatusText = SignalStatus;
        using var progress = new SignalCaptureProgressRelay(p =>
        {
            if (generation != signalGeneration) return;
            ApplyCaptureProgress(p);
        });
        var recorderReturned = false;
        LiveImpactSignalSource? live = null;
        SignalCaptureOutcome? savedOutcome = null;
        var liveProgress = new Progress<LiveImpactProgress>(p => { if (generation == signalGeneration && signalRecording) ApplyLiveImpactProgress(p); });
        try
        {
            signalStorage = await Task.Run(() => SignalStorageMonitor.CheckDestination(path, rate, signalSpaceProbe, inputs.Length)); NotifySignalStorage();
            stop.Token.ThrowIfCancellationRequested();
            var iepe = settings?.Inputs.Any(i => i.ExcitationAmps > 0) == true;
            ApplyIepeDiagnostics(IepeDiagnosticSnapshot.Pending(settings!.Inputs));
            SignalCaptureState = iepe ? "配置供电并等待稳定（5 秒）" : "正在采集";
            SignalStatus = SelectedVoltageDevice!.DisplayName + $" · {inputs.Length} 通道。" +
                (iepe ? "配置 IEPE 后等待 5 秒再记录，现在请勿敲击；可随时停止。" : "连续记录。点击“停止并保存”结束。");
            var outcome = await Task.Run(async () =>
            {
                stop.Token.ThrowIfCancellationRequested();
                ISignalSource source = new VoltageSignalSource(voltageProvider.Open(settings!));
                var handedToRecorder = false;
                try
                {
                    if (liveSettings is not null)
                    { live = new LiveImpactSignalSource(source, setup, liveSettings, liveProgress); activeLiveImpacts = live; source = live; }
                    await using var sink = await SignalFileWriter.CreateAsync(path, source.Header.WithSetup(setup));
                    handedToRecorder = true;
                    var monitor = new SignalStorageMonitor(Path.GetDirectoryName(Path.GetFullPath(path))!, () => sink.BytesWritten, signalSpaceProbe, inputs.Length);
                    return await new ContinuousSignalRecorder().RecordAsync(source, sink, progress, stop.Token, monitor);
                }
                finally { if (!handedToRecorder) source.Dispose(); }
            });
            recorderReturned = true; progress.Flush(); progress.Dispose();
            savedOutcome = outcome;
            SignalCaptureState = outcome.Completion == SignalCompletion.Interrupted ? "已中断 · 完整数据保留" : "已保存";
            SignalStatus = outcome.Completion == SignalCompletion.Interrupted ? "录制中断：" + outcome.Message : $"已停止并保存 {outcome.SampleCount:N0} 点/通道。";
            if (outcome.Completion == SignalCompletion.Interrupted) ErrorMessage = outcome.Message;
            var nextTab = outcome.Completion == SignalCompletion.Interrupted && iepeDiagnostics?.RequiresStop == true ? 9 : 10;
            using var reopen = new CancellationTokenSource(); signalCancellation = reopen; signalRecording = false; SelectedTab = nextTab;
            Changed(nameof(IsSignalRecording)); RefreshSignalCommands();
            var reopenProgress = BeginSignalProgress("校验已保存的记录");
            var restored = await Task.Run(() => SignalFileReader.OpenAsync(path, reopen.Token, reopenProgress));
            if (reopen.IsCancellationRequested) { restored.Dispose(); reopen.Token.ThrowIfCancellationRequested(); }
            AttachSignal(restored); SelectedTab = nextTab;
            if (outcome.Completion == SignalCompletion.Interrupted) ErrorMessage = outcome.Message;
            StatusText = SignalStatus;
        }
        catch (OperationCanceledException)
        {
            SignalStatus = recorderReturned ? "录制已结束；已取消自动打开，可从“信号后处理”稍后检查记录。" : "已取消开始录制。";
            if (!recorderReturned) SignalCaptureState = "未开始";
            StatusText = SignalStatus;
        }
        catch (Exception e) when (IsSignalError(e))
        {
            ErrorMessage = e.Message;
            SignalCaptureState = recorderReturned ? SignalCaptureState : File.Exists(path) ? "录制异常" : "未开始";
            SignalStatus = recorderReturned ? "录制已结束；自动打开失败，可稍后重新打开检查。"
                : File.Exists(path) ? "录制未正常结束；可从“信号后处理”打开以检查可恢复的数据。" : "未开始录制：" + e.Message;
            StatusText = SignalStatus;
        }
        finally
        {
            progress.Dispose(); signalGeneration++; signalRecording = false; signalEnding = false; signalCancellation = null; EndSignalProgress(); IsBusy = false;
            Changed(nameof(IsSignalRecording)); Changed(nameof(DeviceStatus));
            NotifyIepeDiagnostics();
            activeLiveImpacts = null; NotifyLiveImpacts();
        }
        if (live is not null && savedOutcome is not null) await CompleteLiveImpactAsync(live, savedOutcome);
    }

    public async Task<bool> OpenSignalAsync(string path, SignalRecentRecord? expected = null)
    {
        if (IsBusy) return false;
        using var cancel = new CancellationTokenSource(); signalCancellation = cancel;
        IsBusy = true; ErrorMessage = ""; StatusText = "正在检查信号文件的采样块和完整性…";
        var progress = BeginSignalProgress("校验原始记录");
        try
        {
            var reader = await Task.Run(() => SignalFileReader.OpenAsync(path, cancel.Token, progress));
            if (cancel.IsCancellationRequested) { reader.Dispose(); cancel.Token.ThrowIfCancellationRequested(); }
            var owned = ProjectSignalRecords.FirstOrDefault(r => r.Value.Record.Id == reader.Header.Id)?.Value;
            var identity = owned?.Record ?? expected ?? (signalWorkspaceStore is null ? null : SignalRecords.FirstOrDefault(r => r.Record.Id == reader.Header.Id)?.Record);
            if (identity is not null && !identity.Matches(reader)) { reader.Dispose(); throw new FormatException("原始记录标识或采样信息不匹配；当前记录和草稿保留。"); }
            try
            {
                if (owned?.Sha256 is { } hash && await ModalTesting.Storage.Projects.ProjectStore.HashSignalAsync(reader.FilePath, cancel.Token) != hash)
                    throw new FormatException("记录文件与工程归档摘要不一致。");
            }
            catch { reader.Dispose(); throw; }
            AttachSignal(reader); pendingSignalRecipe = null; Changed(nameof(HasPendingSignalRecipe));
            pendingSignalCollection = null; Changed(nameof(HasPendingSignalCollection));
            SelectedTab = 10; StatusText = "已打开独立信号记录，分析参数待计算。"; return true;
        }
        catch (OperationCanceledException) { StatusText = "已取消打开，原记录保留。"; return false; }
        catch (Exception e) when (IsSignalError(e)) { ErrorMessage = "无法打开信号：" + e.Message; return false; }
        finally { signalCancellation = null; EndSignalProgress(); IsBusy = false; }
    }

    private void AttachSignal(SignalFileReader reader)
    {
        signalDraftRestoring = true;
        try
        {
            ReleaseSignalReader(); signalReader = reader;
            signalVisibleStart = 0; signalVisibleEnd = reader.DurationSeconds;
            signalStart = "0"; signalEnd = reader.DurationSeconds.ToString("G17", CultureInfo.InvariantCulture); signalChannel = 0;
            signalOverlap = 50; signalRemoveMean = true; signalWindow = SignalWindows[0]; signalCurve = SignalCurves[0];
            RestoreSignalCalibrations(SignalCalibrationSet.From(Enumerable.Range(0, reader.Header.Channels.Count).Select(reader.Header.RecordedCalibration).ToArray()));
            signalLength = (reader.SampleCount >= 4096 ? 4096 : reader.SampleCount >= 1024 ? 1024 : 256).ToString(CultureInfo.InvariantCulture);
            foreach (var name in new[] { nameof(SignalChannels), nameof(SelectedSignalChannel), nameof(SignalStartSeconds), nameof(SignalEndSeconds),
                nameof(SignalSegmentLength), nameof(SignalOverlap), nameof(SignalRemoveMean), nameof(SignalWindow), nameof(SignalCurve), nameof(SignalRecordSummary), nameof(SignalRecordTitle), nameof(SignalIntegrity), nameof(SignalIntegritySummary), nameof(IsSignalInterrupted), nameof(SignalFilePath) }) Changed(name);
            TrackAttachedSignal(reader);
            InvalidateSignalResult();
        }
        finally { signalDraftRestoring = false; }
        CaptureSignalDraft();
        ActivateFrequencyDraft();
    }
    private void InvalidateSignalResult()
    {
        CancelSignalViewport();
        signalSpectrumViewport.Attach(null, []);
        SignalResult = null; SignalSpectrumPlot = null; SignalStatistics = [];
        ClearSignalReadings();
        SignalTimePlot = null;
        if (signalReader is not null)
        {
            SignalTimePlot = NewSignalPlot($"原始电压概览 · {signalReader.Header.Channels.Count} 通道 · 区间极值", "记录时间 (s)", "电压 (V)");
            SignalTimePlot.Legends.Add(new Legend());
            for (var c = 0; c < signalReader.Header.Channels.Count; c++)
            {
                var line = new LineSeries { Title = signalReader.Header.Channels[c].Name, Color = SignalChannelColor(c), LineStyle = c % 2 == 0 ? LineStyle.Solid : LineStyle.Dash, StrokeThickness = 1 };
                line.Points.AddRange(signalReader.Overview(c).Select(p => new DataPoint(p.Seconds, p.Value))); SignalTimePlot.Series.Add(line);
            }
        }
        UpdateSignalParameterPreview(); PrepareSignalTimePlot();
        SignalWaveformDetail = "极值概览 · 放大可看原始样本 · Shift + 左键拖动选段";
        NotifySignalResult();
        CaptureSignalDraft();
    }
    private void NotifySignalResult()
    {
        RefreshBackground();
        foreach (var name in new[] { nameof(SignalResult), nameof(SignalTimePlot), nameof(SignalSpectrumPlot), nameof(SignalStatistics), nameof(SignalAnalysisSummary) }) Changed(name);
        RefreshSignalCommands();
    }
    private SignalAnalysisOptions SignalOptions()
    {
        if (signalReader is null) throw new ArgumentException("请先打开信号记录。");
        var a = double.Parse(signalStart, CultureInfo.InvariantCulture); var b = double.Parse(signalEnd, CultureInfo.InvariantCulture);
        var range = SignalSampleRange.FromSeconds(a, b, signalReader.Header.ActualRateHz, signalReader.SampleCount);
        var options = new SignalAnalysisOptions(signalChannel, range.Start, range.Count, int.Parse(signalLength, CultureInfo.InvariantCulture), signalOverlap, signalWindow.Kind, signalRemoveMean, SnapshotSignalCalibrations());
        options.Validate(signalReader.SampleCount); return options;
    }

    public async Task AnalyzeSignalAsync()
    {
        if (IsBusy || signalReader is null) return;
        SignalAnalysisOptions options;
        try { options = SignalOptions(); }
        catch (Exception e) when (IsSignalError(e)) { ErrorMessage = e.Message; return; }
        using var cancel = new CancellationTokenSource(); signalCancellation = cancel; IsBusy = true; ErrorMessage = ""; StatusText = "正在分段计算统计量和频谱…";
        var progress = BeginSignalProgress("计算统计量与频谱");
        try
        {
            var computed = await Task.Run(() => new SignalAnalyzer().AnalyzeAsync(signalReader!, options, cancel.Token, progress));
            cancel.Token.ThrowIfCancellationRequested(); PublishSignalResult(computed); CacheSelectedRegionResult(computed);
            StatusText = "信号分析完成；结果与原始记录分开保存。";
        }
        catch (OperationCanceledException) { StatusText = "已取消分析，原始信号未改变。"; }
        catch (Exception e) when (IsSignalError(e)) { ErrorMessage = "信号分析失败：" + e.Message; }
        finally { signalCancellation = null; EndSignalProgress(); IsBusy = false; }
    }

    private void PublishSignalResult(SignalAnalysisResult result)
    {
        signalSpectrumViewport.Attach(null, []);
        SignalResult = result; ClearSignalReadings(); var s = result.Statistics; var calibration = result.Options.CalibrationForChannel();
        SignalStatistics = new[] { ("均值", s.Mean), ("最小值", s.Minimum), ("最大值", s.Maximum), ("峰峰值", s.PeakToPeak), ("RMS", s.Rms), ("标准差（总体）", s.StandardDeviation) }
            .Select(v => new SignalStatisticRow(v.Item1, v.Item2, calibration.UnitLabel())).ToArray();
        SignalTimePlot = TimeSignalPlot(result.Waveform, calibration.Kind == SignalSensorKind.Voltage ? "所选时间段 · 原始电压" : "所选时间段 · 灵敏度换算", calibration.UnitLabel());
        PrepareSignalTimePlot(result.Options.StartSample / result.Header.ActualRateHz, (result.Options.StartSample + result.Options.SampleCount) / result.Header.ActualRateHz);
        RebuildSignalSpectrum(); NotifySignalResult(); CaptureSignalDraft();
    }

    public async Task SaveSignalOutputAsync(string path, string kind)
    {
        if (signalReader is null || (kind == "recipe" ? !CanSaveSignalRecipe : !CanExportSignal)) return;
        if (kind == "background" && !CanExportBackground) return;
        var reader = signalReader; var result = SignalResult;
        using var cancel = new CancellationTokenSource(); signalCancellation = cancel; IsBusy = true; ErrorMessage = ""; StatusText = "正在保存信号分析输出…";
        var progress = BeginSignalProgress("保存分析输出");
        try
        {
            var extension = kind switch
            {
                "recipe" => ".json",
                "time" or "spectrum" or "background" => ".csv",
                _ => throw new ArgumentException("无法识别信号分析输出类型，请重新选择导出操作。")
            };
            path = SignalOutputPath(path, extension);
            var options = kind == "recipe" ? SignalOptions() : result!.Options;
            await Task.Run(() => kind switch
            {
                "time" => SignalAnalysisFiles.ExportTimeAsync(path, reader, options, cancel.Token, progress),
                "recipe" => SignalAnalysisFiles.SaveRecipeAsync(path, reader.FilePath, reader.SampleCount, reader.Header, reader.Footer, options, cancel.Token),
                "background" => SignalAnalysisFiles.ExportBackgroundAsync(path, result!, BackgroundMetrics!, backgroundReferenceResult,
                    backgroundReferenceResult is { } baseline ? SignalBackgroundAnalyzer.Calculate(baseline, new(backgroundState.MinimumHz, backgroundState.MaximumHz)) : null,
                    BackgroundComparison, new(backgroundState.MinimumHz, backgroundState.MaximumHz), cancel.Token),
                _ => SignalAnalysisFiles.ExportSpectrumAsync(path, result!, cancel.Token, progress)
            });
            StatusText = "已保存 " + Path.GetFileName(path);
        }
        catch (OperationCanceledException) { StatusText = "已取消导出，原输出文件保留。"; }
        catch (Exception e) when (IsSignalError(e)) { ErrorMessage = "无法保存信号分析输出：" + SignalOutputError(e); StatusText = "未保存信号分析输出。"; }
        finally { signalCancellation = null; EndSignalProgress(); IsBusy = false; }
    }

    private string SignalOutputPath(string path, string extension)
    {
        string fullPath;
        try { fullPath = Path.GetFullPath(path); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException)
        { throw new ArgumentException("保存路径无效，请重新选择文件名和保存位置。", e); }
        if (IsSamePath(signalReader?.FilePath) || IsSamePath(ProjectPath) || ProjectSignalRecords.Any(r => IsSamePath(r.FilePath)))
            throw new ArgumentException("不能用分析输出覆盖工程或原始信号记录，请另选文件名。");
        if (!string.Equals(Path.GetExtension(fullPath), extension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"此项输出请使用 {extension} 扩展名，请修改文件名后重试。");
        return fullPath;

        bool IsSamePath(string? source) => !string.IsNullOrWhiteSpace(source) &&
            string.Equals(fullPath, Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase);
    }

    private static string SignalOutputError(Exception error) => error switch
    {
        DirectoryNotFoundException => "保存目录不存在或已断开，请选择可用的目录。",
        UnauthorizedAccessException => "文件被占用、只读或没有写入权限，请关闭占用程序或更换保存位置。",
        PathTooLongException => "保存路径过长，请缩短文件名或选择较浅的目录。",
        IOException e when (e.HResult & 0xffff) is 32 or 33 => "目标文件正被其他程序占用，请关闭该文件或换一个文件名。",
        _ => error.Message
    };

    public async Task OpenSignalRecipeAsync(string path)
    {
        if (IsBusy) return;
        SignalAnalysisRecipe? recipe = null; string? recording = null;
        using var cancel = new CancellationTokenSource(); signalCancellation = cancel; IsBusy = true; ErrorMessage = "";
        BeginSignalProgress("读取分析方案");
        try
        {
            recipe = await SignalAnalysisFiles.ReadRecipeAsync(path, cancel.Token);
            recording = Path.GetFullPath(recipe.RecordingFile, Path.GetDirectoryName(Path.GetFullPath(path))!);
            cancel.Token.ThrowIfCancellationRequested();
            pendingSignalRecipe = recipe; Changed(nameof(HasPendingSignalRecipe));
            if (!File.Exists(recording))
            {
                SelectedTab = 10; StatusText = "方案的原始记录已移动或缺失，请定位原始记录；当前分析保留。";
                return;
            }
        }
        catch (OperationCanceledException) { StatusText = "已取消打开分析方案。"; return; }
        catch (Exception e) when (IsSignalError(e)) { ErrorMessage = e.Message; return; }
        finally { signalCancellation = null; EndSignalProgress(); IsBusy = false; }
        await ApplySignalRecipeAsync(recipe!, recording!);
    }

    private static bool IsSignalError(Exception e) => IsVoltageError(e) || e is FormatException or OverflowException or UnauthorizedAccessException or System.Text.Json.JsonException;
    private static PlotModel NewSignalPlot(string title, string x, string y)
    {
        var p = new PlotModel { Title = title, TitleFontSize = 13, DefaultFont = "Microsoft YaHei UI", DefaultFontSize = 11,
            TextColor = OxyColor.Parse("#526278"), TitleColor = OxyColor.Parse("#172B42"), PlotAreaBorderColor = OxyColor.Parse("#DCE3EC"), Background = OxyColors.White, Culture = CultureInfo.InvariantCulture };
        foreach (var axis in new[] { new LinearAxis { Position = AxisPosition.Bottom, Title = x }, new LinearAxis { Position = AxisPosition.Left, Title = y, StringFormat = "G5" } })
        { axis.MajorGridlineStyle = LineStyle.Solid; axis.MajorGridlineColor = OxyColor.Parse("#EDF0F5"); p.Axes.Add(axis); }
        return p;
    }
    private static PlotModel TimeSignalPlot(IEnumerable<SignalTimePoint> points, string title, string unit)
    {
        var plot = NewSignalPlot(title, "记录时间 (s)", $"幅值 ({unit})");
        var line = new LineSeries { Color = OxyColor.Parse("#2458A6"), StrokeThickness = 1.2, CanTrackerInterpolatePoints = false, TrackerFormatString = "时间 {2:G9} s\n幅值 {4:G9} " + unit };
        line.Points.AddRange(points.Select(p => new DataPoint(p.Seconds, p.Value))); plot.Series.Add(line); return plot;
    }
    private PlotModel LiveSignalPlot(SignalCaptureProgress progress)
    {
        var plot = NewSignalPlot("", "记录时间 (s)", "电压 (V)");
        plot.IsLegendVisible = !SplitSignalChannels; // Separate axes already identify each channel.
        plot.Legends.Add(new Legend { LegendPlacement = LegendPlacement.Outside, LegendPosition = LegendPosition.TopRight,
            LegendOrientation = LegendOrientation.Horizontal, LegendBackground = OxyColors.White });
        if (SplitSignalChannels) plot.Axes.RemoveAt(1);
        var first = signalPreviewGroup * signalPreviewGroupSize;
        var channels = Math.Min(signalPreviewGroupSize, progress.Preview!.Channels.Count - first);
        for (var slot = 0; slot < channels; slot++)
        {
            var c = first + slot;
            var title = signalLiveChannelNames.ElementAtOrDefault(c) ?? $"通道 {c + 1}";
            var line = new LineSeries { Title = title, Color = SignalChannelColor(c), LineStyle = c % 2 == 0 ? LineStyle.Solid : LineStyle.Dash, StrokeThickness = 1.2 };
            if (SplitSignalChannels)
            {
                line.YAxisKey = "channel-" + c;
                plot.Axes.Add(new LinearAxis { Key = line.YAxisKey, Position = AxisPosition.Left, Title = title + " (V)",
                    StartPosition = (channels - slot - 1d) / channels + (slot == channels - 1 ? 0 : .1 / channels), EndPosition = (channels - slot) / (double)channels - (slot == 0 ? 0 : .1 / channels), StringFormat = "G4",
                    MajorGridlineStyle = LineStyle.Solid, MajorGridlineColor = OxyColor.Parse("#EDF0F5") });
            }
            var points = progress.Preview.Channels[c];
            line.CanTrackerInterpolatePoints = false;
            line.Points.AddRange(points.Select(p => new DataPoint(p.Sample / progress.ActualRateHz, p.Volts)));
            plot.Series.Add(line);
        }
        return plot;
    }
    private static OxyColor SignalChannelColor(int channel) => OxyColor.Parse(new[] { "#2458A6", "#B66A12", "#287A55", "#8C4F9E", "#B44752", "#277D8E", "#6A6842", "#6252A8" }[channel % 8]);
    private void RebuildSignalSpectrum()
    {
        SignalFrequencyA = SignalFrequencyB = null; RefreshSignalPeaks(); NotifySignalReadings();
        if (SignalResult is not { } result) { signalSpectrumViewport.Attach(null, []); SignalSpectrumPlot = null; Changed(nameof(SignalSpectrumPlot)); return; }
        var calibration = result.Options.CalibrationForChannel();
        var unit = signalCurve.Kind == 0 ? calibration.UnitLabel() : signalCurve.Kind == 1 ? calibration.PowerUnitLabel() : calibration.PowerUnitLabel() + "/Hz";
        var p = NewSignalPlot(signalCurve.Label + " / " + unit, "频率 (Hz)", (signalCurve.Kind == 0 ? "峰值幅值" : signalCurve.Kind == 1 ? "功率谱" : "PSD") + $" ({unit})");
        var line = new LineSeries { Color = OxyColor.Parse("#2458A6"), StrokeThickness = 1.5, CanTrackerInterpolatePoints = false, TrackerFormatString = "频率 {2:G9} Hz\n数值 {4:G9} " + unit };
        line.Points.AddRange(result.Spectrum.Select(b => new DataPoint(b.FrequencyHz, signalCurve.Kind == 0 ? b.FftPeakAmplitude : signalCurve.Kind == 1 ? b.PowerSpectrum : b.PowerDensity)));
        p.Series.Add(line); signalSpectrumViewport.Attach(result, [p]); SignalSpectrumPlot = p; Changed(nameof(SignalSpectrumPlot));
    }
}
