using System.Globalization;
using System.IO;
using ModalTesting.Acquisition;
using ModalTesting.Core.Acquisition;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Axes;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed record ScenarioOption(SimulationScenario Kind, string Label);
public sealed record ImpactRow(int Number, ImpactEntry Entry)
{
    public string Origin => Entry.Record.Origin == CaptureOrigin.Simulation ? "模拟" : "回放";
    public string Decision => Entry.Decision switch { ImpactDecision.Accepted => "已接受", ImpactDecision.Rejected => "已拒绝", _ => "待复核" };
    public string Quality => Entry.Record.QualitySummary;
    public double ForcePeak => Entry.Record.ForcePeakNewtons;
    public double ResponsePeak => Entry.Record.ResponsePeakSi;
    public override string ToString() => $"第 {Number} 条，{Origin}，{Decision}";
}

/// <summary>Editable text is committed only by Apply or Start; historical records keep their own calibration.</summary>
public sealed class AcquisitionSetup
{
    public string SampleRate { get; set; } = "4096";
    public string SampleCount { get; set; } = "4096";
    public string PreTrigger { get; set; } = "256";
    public string TriggerForce { get; set; } = "20";
    public string ForceSensitivity { get; set; } = "10";
    public string ResponseSensitivity { get; set; } = "10";
    public string ForceRange { get; set; } = "10";
    public string ResponseRange { get; set; } = "10";
    public string ForcePoint { get; set; } = "F1";
    public string ResponsePoint { get; set; } = "R1";
    public string ForceDirection { get; set; } = "+Z";
    public string ResponseDirection { get; set; } = "+Z";
    private static double Number(string value) => double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
    private static int Integer(string value) => int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);
    public AcquisitionSettings ToSettings() => new(Integer(SampleRate), Integer(SampleCount), Integer(PreTrigger), Number(TriggerForce),
        new("力锤", ForcePoint, ForceDirection, SignalQuantity.Force, Number(ForceSensitivity) / 1000, Number(ForceRange)),
        new("响应", ResponsePoint, ResponseDirection, SignalQuantity.Acceleration, Number(ResponseSensitivity) / 1000, Number(ResponseRange)));
    private static string Text(double value) => value.ToString("G17", CultureInfo.InvariantCulture);
    public static AcquisitionSetup FromSettings(AcquisitionSettings s) => new()
    {
        SampleRate = Text(s.SampleRateHz), SampleCount = Text(s.SampleCount), PreTrigger = Text(s.PreTriggerSamples), TriggerForce = Text(s.TriggerNewtons),
        ForceSensitivity = Text(s.Force.VoltsPerUnit * 1000), ResponseSensitivity = Text(s.Response.VoltsPerUnit * 1000),
        ForceRange = Text(s.Force.RangeVolts), ResponseRange = Text(s.Response.RangeVolts),
        ForcePoint = s.Force.Point, ResponsePoint = s.Response.Point, ForceDirection = s.Force.Direction, ResponseDirection = s.Response.Direction
    };
}

public sealed partial class MainWindowViewModel
{
    private AcquisitionSettings acquisitionSettings = AcquisitionSettings.Default;
    private readonly List<ImpactEntry> impacts = [];
    private CancellationTokenSource? acquisitionCancellation;
    private long acquisitionGeneration;
    private bool isAcquiring;
    private bool refreshingImpacts;
    private CaptureState captureState;
    private ImpactRow? selectedImpact;
    private PlotModel? forcePlot, responsePlot;
    public AcquisitionSetup Setup { get; private set; } = new();
    public IReadOnlyList<ScenarioOption> Scenarios { get; } = Array.AsReadOnly(new[] {
        new ScenarioOption(SimulationScenario.SingleImpact, "正常单次敲击"), new ScenarioOption(SimulationScenario.DoubleImpact, "连击演示"),
        new ScenarioOption(SimulationScenario.Overload, "过载演示"), new ScenarioOption(SimulationScenario.NoImpact, "无敲击（测试停止/未触发）"),
        new ScenarioOption(SimulationScenario.TwoModes, "双模态敲击（120 / 180 Hz）") });
    public ScenarioOption SelectedScenario { get; set; } = new(SimulationScenario.SingleImpact, "正常单次敲击");
    public IReadOnlyList<ImpactRow> ImpactRows { get; private set; } = Array.Empty<ImpactRow>();
    public string RejectionReason { get; set; } = "人工复核拒绝";
    public bool IsAcquiring => isAcquiring;
    public CaptureState CaptureState => captureState;
    public string CaptureStateLabel => captureState switch
    {
        CaptureState.Armed => "等待触发", CaptureState.Recording => "已触发，正在记录", CaptureState.Review => "记录完整，请复核",
        CaptureState.Stopped => "已停止，未完成的记录已丢弃", CaptureState.Faulted => "本次未完成，请查看提示", _ => "就绪"
    };
    public string DeviceStatus => IsSignalRecording ? (UseSignalDemo ? "数据源：连续信号演示（非实测）" : "数据源：USB-4431 连续记录") : IsVoltageCapturing ? "数据源：USB-4431 原始电压" : IsAcquiring ? "数据源：" + activeSourceLabel : "硬件状态见“信号采集”页";
    private string activeSourceLabel = "模拟";
    public string AcquisitionSummary => $"{impacts.Count} 条记录 · 接受 {impacts.Count(e => e.Decision == ImpactDecision.Accepted)} · 拒绝 {impacts.Count(e => e.Decision == ImpactDecision.Rejected)} · 待复核 {impacts.Count(e => e.Decision == ImpactDecision.Pending)}";
    public string AppliedSetupSummary => $"已应用：{acquisitionSettings.SampleRateHz} Hz / {acquisitionSettings.SampleCount} 点 / 预触发 {acquisitionSettings.PreTriggerSamples} 点 / 阈值 {acquisitionSettings.TriggerNewtons:G6} N；记录时长 {acquisitionSettings.SampleCount / (double)acquisitionSettings.SampleRateHz:G4} s。";
    public string SelectedImpactSummary => SelectedImpact is { } row
        ? $"第 {row.Number} 条 · {row.Origin} · {row.Entry.Record.Settings.SampleRateHz} Hz / {row.Entry.Record.Samples.Count} 点 · 触发点索引 {row.Entry.Record.Settings.PreTriggerSamples}（从 0 计）\n{row.Quality}\n来源：{row.Entry.Record.Source}" +
            (row.Entry.Decision == ImpactDecision.Rejected ? $"\n拒绝原因：{row.Entry.Reason}" : "")
        : "完成一次采集后，在此查看原始记录。横轴 0 ms 为正向越过触发阈值的位置。";
    public ImpactRow? SelectedImpact
    {
        get => selectedImpact;
        set
        {
            if (IsAcquiring || refreshingImpacts || (value is not null && !ImpactRows.Contains(value)) || !Set(ref selectedImpact, value)) return;
            ShowImpact(value?.Entry.Record); Changed(nameof(SelectedImpactSummary)); RefreshAcquisitionCommands();
        }
    }
    public PlotModel? ForcePlot { get => forcePlot; private set => Set(ref forcePlot, value); }
    public PlotModel? ResponsePlot { get => responsePlot; private set => Set(ref responsePlot, value); }
    public RelayCommand ApplyAcquisitionCommand { get; private set; } = null!;
    public RelayCommand StartSimulationCommand { get; private set; } = null!;
    public RelayCommand StopAcquisitionCommand { get; private set; } = null!;
    public RelayCommand AcceptImpactCommand { get; private set; } = null!;
    public RelayCommand RejectImpactCommand { get; private set; } = null!;
    public RelayCommand ResetImpactReviewCommand { get; private set; } = null!;
    public RelayCommand ReplayImpactCommand { get; private set; } = null!;

    private void InitializeAcquisition()
    {
        SelectedScenario = Scenarios[0];
        ApplyAcquisitionCommand = new(() => ApplyAcquisitionSettings(), () => !IsBusy);
        StartSimulationCommand = new(() => _ = CaptureSimulationAsync(), () => !IsBusy);
        StopAcquisitionCommand = new(CancelAcquisition, () => IsAcquiring);
        AcceptImpactCommand = new(() => ReviewImpact(ImpactDecision.Accepted), () => !IsBusy && SelectedImpact is not null);
        RejectImpactCommand = new(() => ReviewImpact(ImpactDecision.Rejected), () => !IsBusy && SelectedImpact is not null);
        ResetImpactReviewCommand = new(() => ReviewImpact(ImpactDecision.Pending), () => !IsBusy && SelectedImpact is not null);
        ReplayImpactCommand = new(() => _ = ReplaySelectedImpactAsync(), () => !IsBusy && SelectedImpact is not null);
    }
    public bool ApplyAcquisitionSettings()
    {
        if (IsBusy) return false;
        try
        {
            var settings = Setup.ToSettings();
            if (settings != acquisitionSettings) { acquisitionSettings = settings; MarkProjectChanged(); }
            ErrorMessage = ""; Changed(nameof(AppliedSetupSummary)); StatusText = "采集设置已应用；已有记录仍保留各自的原始设置。";
            return true;
        }
        catch (Exception error) when (error is ArgumentException or FormatException or OverflowException)
        { ErrorMessage = "采集设置无效：" + error.Message; return false; }
    }
    public async Task CaptureSimulationAsync(bool paced = true, CancellationToken cancellationToken = default)
    {
        if (!ApplyAcquisitionSettings()) return;
        if (impacts.Count >= AcquisitionSession.MaximumRecords || impacts.Sum(e => e.Record.Samples.Count) + acquisitionSettings.SampleCount > AcquisitionSession.MaximumTotalSamples)
        { ErrorMessage = "当前工程已达到敲击记录上限，请保存后新建工程。"; return; }
        await RunCaptureAsync(new SimulatedImpactSource(acquisitionSettings, SelectedScenario.Kind, paced), null, cancellationToken);
    }
    public async Task ReplaySelectedImpactAsync(bool paced = true, CancellationToken cancellationToken = default)
    {
        if (IsBusy || SelectedImpact is null) return;
        var original = SelectedImpact.Entry.Record;
        await RunCaptureAsync(new RecordReplaySource(original, paced), original, cancellationToken);
    }
    private async Task RunCaptureAsync(IAcquisitionSource source, ImpactRecord? replayOriginal, CancellationToken token)
    {
        if (IsBusy) return;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        acquisitionCancellation = cancellation;
        var generation = ++acquisitionGeneration;
        isAcquiring = true; activeSourceLabel = source.Origin == CaptureOrigin.Simulation ? "模拟（非实测）" : "工程原始记录回放";
        IsBusy = true; Changed(nameof(IsAcquiring)); Changed(nameof(DeviceStatus)); ErrorMessage = ""; SelectedTab = 1;
        SetCaptureState(CaptureState.Armed);
        var progress = new Progress<CaptureState>(state => { if (generation == acquisitionGeneration && IsAcquiring) SetCaptureState(state); });
        try
        {
            var record = await Task.Run(() => new ImpactRecorder().CaptureAsync(source, progress, cancellation.Token), cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (replayOriginal is null)
            {
                impacts.Add(new ImpactEntry(record, ImpactDecision.Pending, ""));
                RefreshImpactRows(record.Id); MarkProjectChanged();
            }
            else
            {
                if (!record.Samples.SequenceEqual(replayOriginal.Samples) || record.Settings != replayOriginal.Settings)
                    throw new InvalidDataException("回放与原始记录不一致。");
                ShowImpact(record);
            }
            SetCaptureState(CaptureState.Review);
            StatusText = replayOriginal is null ? "模拟敲击记录完整，待人工复核；原始电压已保留。" : "回放完成：触发和原始样本一致；未增加重复记录或改变复核状态。";
        }
        catch (OperationCanceledException)
        { SetCaptureState(CaptureState.Stopped); StatusText = "已停止采集/回放；已有完整记录保留。"; }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or InvalidOperationException)
        { SetCaptureState(CaptureState.Faulted); ErrorMessage = error.Message; StatusText = "本次采集/回放失败，已有记录保持不变。"; }
        finally
        {
            acquisitionGeneration++; acquisitionCancellation = null; isAcquiring = false;
            Changed(nameof(IsAcquiring)); Changed(nameof(DeviceStatus)); IsBusy = false;
        }
    }
    public void CancelAcquisition() => acquisitionCancellation?.Cancel();
    private void SetCaptureState(CaptureState state)
    {
        captureState = state; Changed(nameof(CaptureState)); Changed(nameof(CaptureStateLabel));
        if (state is CaptureState.Armed or CaptureState.Recording) StatusText = activeSourceLabel + " · " + CaptureStateLabel;
    }
    private void ReviewImpact(ImpactDecision decision)
    {
        if (IsBusy || SelectedImpact is null) return;
        var index = SelectedImpact.Number - 1; var old = impacts[index];
        try
        {
            var updated = new ImpactEntry(old.Record, decision, decision == ImpactDecision.Rejected ? RejectionReason.Trim() : "");
            if (old == updated) return;
            impacts[index] = updated; RefreshImpactRows(old.Record.Id); MarkProjectChanged(); ErrorMessage = "";
            StatusText = "已更新敲击复核状态，原始波形保持不变。";
        }
        catch (ArgumentException error) { ErrorMessage = error.Message; }
    }
    private void RefreshImpactRows(Guid? selectedId)
    {
        // Changing ItemsSource clears WPF's SelectedItem before the new selection is applied.
        refreshingImpacts = true;
        try
        {
            ImpactRows = Array.AsReadOnly(impacts.Select((e, i) => new ImpactRow(i + 1, e)).ToArray());
            Changed(nameof(ImpactRows));
            selectedImpact = ImpactRows.FirstOrDefault(r => r.Entry.Record.Id == selectedId) ?? ImpactRows.LastOrDefault();
            foreach (var property in new[] { nameof(SelectedImpact), nameof(AcquisitionSummary), nameof(SelectedImpactSummary) }) Changed(property);
            ShowImpact(selectedImpact?.Entry.Record); RefreshAcquisitionCommands(); RefreshSpectralInputs();
        }
        finally { refreshingImpacts = false; }
    }
    private void RestoreAcquisition(AcquisitionSession? session)
    {
        acquisitionSettings = session?.Settings ?? AcquisitionSettings.Default;
        Setup = AcquisitionSetup.FromSettings(acquisitionSettings); Changed(nameof(Setup)); Changed(nameof(AppliedSetupSummary));
        impacts.Clear(); if (session is not null) impacts.AddRange(session.Entries);
        RefreshImpactRows(null); SetCaptureState(impacts.Count == 0 ? CaptureState.Idle : CaptureState.Review);
    }
    private void RefreshAcquisitionCommands()
    {
        ApplyAcquisitionCommand?.Refresh(); StartSimulationCommand?.Refresh(); StopAcquisitionCommand?.Refresh();
        AcceptImpactCommand?.Refresh(); RejectImpactCommand?.Refresh(); ResetImpactReviewCommand?.Refresh(); ReplayImpactCommand?.Refresh();
    }
    private void ShowImpact(ImpactRecord? record)
    {
        ForcePlot = record is null ? null : BuildTimePlot(record, true);
        ResponsePlot = record is null ? null : BuildTimePlot(record, false);
    }
    private static PlotModel BuildTimePlot(ImpactRecord record, bool force)
    {
        var channel = force ? record.Settings.Force : record.Settings.Response;
        var model = new PlotModel { Title = $"{channel.Name} · {channel.Point} {channel.Direction} ({channel.Unit})", TitleFontSize = 13,
            DefaultFont = "Microsoft YaHei UI", DefaultFontSize = 11, Background = OxyColors.White, Culture = CultureInfo.InvariantCulture,
            TextColor = OxyColor.Parse("#526278"), TitleColor = OxyColor.Parse("#172B42"), PlotAreaBorderColor = OxyColor.Parse("#DCE3EC") };
        model.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Title = "相对触发时间 (ms)", MajorGridlineStyle = LineStyle.Solid, MajorGridlineColor = OxyColor.Parse("#EDF0F5") });
        model.Axes.Add(new LinearAxis { Position = AxisPosition.Left, StringFormat = "G4" });
        var series = new LineSeries { Color = OxyColor.Parse(force ? "#B66A12" : "#2458A6"), StrokeThickness = 1.5,
            CanTrackerInterpolatePoints = false, TrackerFormatString = "时间: {2:0.####} ms\n数值: {4:G8} " + channel.Unit };
        for (var i = 0; i < record.Samples.Count; i++)
        {
            var sample = record.Samples[i];
            series.Points.Add(new DataPoint((i - record.Settings.PreTriggerSamples) * 1000d / record.Settings.SampleRateHz,
                channel.ToSi(force ? sample.ForceVolts : sample.ResponseVolts)));
        }
        model.Series.Add(series);
        model.Annotations.Add(new LineAnnotation { Type = LineAnnotationType.Vertical, X = 0, Color = OxyColors.Gray, LineStyle = LineStyle.Dash });
        return model;
    }
}
