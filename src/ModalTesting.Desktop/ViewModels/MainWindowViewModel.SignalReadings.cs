using System.Globalization;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;
using ModalTesting.Storage.Signals;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Axes;

namespace ModalTesting.Desktop.ViewModels;

public sealed record SignalCursorChoice(int Slot, string Label);

public sealed partial class MainWindowViewModel
{
    private CancellationTokenSource? signalReadingCancellation;
    private Task signalReadingTask = Task.CompletedTask;
    private long signalReadingGeneration;
    private string signalPeakStart = "0", signalPeakEnd = "", signalPeakError = "", signalReadingError = "", signalTimeInput = "0", signalFrequencyInput = "0";
    private SignalPeak? selectedSignalPeak;
    private SignalCursorChoice signalCursorMode = new(0, "浏览 / 选段");
    private readonly List<Annotation> signalTimeMarkers = [], signalFrequencyMarkers = [];
    public IReadOnlyList<SignalCursorChoice> SignalCursorModes { get; } = [new(0, "浏览 / 选段"), new(1, "点击固定 A"), new(2, "点击固定 B")];
    public SignalCursorChoice SignalCursorMode
    {
        get => signalCursorMode;
        set { if (value is not null && SignalCursorModes.Contains(value) && Set(ref signalCursorMode, value) && value.Slot != 0) SelectSignalOnChart = false; }
    }
    public bool CanReadSignal => !IsBusy && SignalResult is not null;
    public bool CanLocateSignalPeak => CanReadSignal && SelectedSignalPeak is { } peak && SignalPeaks.Contains(peak);
    public string SignalPeakStart { get => signalPeakStart; set { if (!IsBusy && Set(ref signalPeakStart, value)) RefreshSignalPeaks(); } }
    public string SignalPeakEnd { get => signalPeakEnd; set { if (!IsBusy && Set(ref signalPeakEnd, value)) RefreshSignalPeaks(); } }
    public string SignalPeakError { get => signalPeakError; private set => Set(ref signalPeakError, value); }
    public string SignalReadingError { get => signalReadingError; private set => Set(ref signalReadingError, value); }
    public string SignalTimeInput { get => signalTimeInput; set => Set(ref signalTimeInput, value); }
    public string SignalFrequencyInput { get => signalFrequencyInput; set => Set(ref signalFrequencyInput, value); }
    public IReadOnlyList<SignalPeak> SignalPeaks { get; private set; } = [];
    public SignalTimeReading? SignalTimeA { get; private set; }
    public SignalTimeReading? SignalTimeB { get; private set; }
    public SignalFrequencyReading? SignalFrequencyA { get; private set; }
    public SignalFrequencyReading? SignalFrequencyB { get; private set; }
    public string SignalSpectrumUnit => SignalResult is not { } r ? "—" : signalCurve.Kind == 0 ? r.Options.CalibrationForChannel().UnitLabel()
        : r.Options.CalibrationForChannel().PowerUnitLabel() + (signalCurve.Kind == 2 ? "/Hz" : "");
    public string SignalPeakSummary => SignalResult is not { } r ? "计算后列出当前谱型的主要频谱峰。"
        : $"{signalCurve.Label} · {SignalSpectrumUnit} · Δf = {r.Header.ActualRateHz / r.Options.SegmentLength:G6} Hz\n最多 10 个局部峰，谱值至少为带内最大值的 1%；不含 DC / 奈奎斯特端点。频率取实际频点，不插值；频谱峰不等同于模态固有频率。";
    public SignalPeak? SelectedSignalPeak
    {
        get => selectedSignalPeak;
        set
        {
            if (Set(ref selectedSignalPeak, value))
            {
                Changed(nameof(CanLocateSignalPeak)); LocateSelectedSignalPeak();
            }
        }
    }
    public void LocateSelectedSignalPeak()
    {
        if (!CanLocateSignalPeak || SelectedSignalPeak is not { } peak || SignalSpectrumPlot is not { } plot || SignalResult is not { } result) return;
        PinSignalFrequency(peak.FrequencyHz, 1);
        var step = result.Header.ActualRateHz / result.Options.SegmentLength;
        plot.Axes.Single(a => a.Position == AxisPosition.Bottom).Zoom(Math.Max(0, peak.FrequencyHz - step * 5), Math.Min(result.Header.ActualRateHz / 2, peak.FrequencyHz + step * 5));
        plot.Axes.Single(a => a.Position == AxisPosition.Left).Reset();
        plot.InvalidatePlot(false);
    }

    public string SignalQualitySummary
    {
        get
        {
            if (SignalResult is not { Quality: { } q } r) return "计算后检查所选通道与区段的原始电压。文件校验通过不代表信号质量合格。";
            var notes = new List<string>();
            if (q.OverloadCount > 0) notes.Add($"疑似削顶：{q.OverloadCount:N0} 点达到或超过 ±{q.RangeVolts:G6} V；检查输入量程、信号源和接线。各门槛的首末位置见下方。");
            else if (q.NearLimitCount > 0 && q.H1RangeScreenCount == 0) notes.Add($"接近量程：{q.NearLimitCount:N0} 点达到量程的 98%；建议检查输入余量。");
            if (q.H1RangeScreenCount > 0) notes.Add($"H1 保守筛查：{q.H1RangeScreenCount:N0} 点达到量程的 99.9%（±{q.RangeVolts * SignalQuality.H1RangeScreenFraction:G6} V）。敲击复核和 H1 使用此门槛；请减小激励或使用设备支持的更大量程后重测。这不等于已确认削顶。");
            if (q.IsConstant) notes.Add("选段内所有样本相同；检查所选区段、信号源与连接，不能据此断定传感器断开。");
            if (q.HasDominantOffset) notes.Add("均值幅值不小于交流 RMS，存在较明显的直流分量；结合耦合方式和信号用途复核，软件不自动修正。");
            if (notes.Count == 0) notes.Add("未触发本页的量程、恒定值或直流占优提示；不代表已通过传感器标定或全部质量检查。");
            return $"{r.Header.Channels[r.Options.Channel].Name} · [{r.Options.StartSample / r.Header.ActualRateHz:G7}, {(r.Options.StartSample + r.Options.SampleCount) / r.Header.ActualRateHz:G7}) s\n" + string.Join("\n", notes);
        }
    }
    public IReadOnlyList<SignalStatisticRow> SignalQualityRows => SignalResult?.Quality is not { } q ? [] :
    [new("原始电压绝对峰值", q.AbsolutePeakVolts, "V"), new("量程占用", q.RangeUsagePercent, "%", "G6"),
     new("原始电压均值", q.MeanVolts, "V"), new("交流 RMS（去直流）", q.AcRmsVolts, "V"),
     new("接近量程点数（≥98%）", q.NearLimitCount, "点", "N0"), new("达到量程点数（≥100%）", q.OverloadCount, "点", "N0"),
     new("H1 保守筛查点数（≥99.9%）", q.H1RangeScreenCount, "点", "N0")];
    public string SignalQualityLocations => SignalResult is not { Quality: { } q } r ? "" :
        $"绝对峰值首次位置：{q.PeakSample / r.Header.ActualRateHz:G9} s（样本 {q.PeakSample}）" +
        (q.FirstOverloadSample is { } a && q.LastOverloadSample is { } b ? $"\n达到量程首 / 末位置：{a / r.Header.ActualRateHz:G9} / {b / r.Header.ActualRateHz:G9} s。" : "") +
        (q.FirstH1RangeScreenSample is { } c && q.LastH1RangeScreenSample is { } d ? $"\nH1 保守筛查首 / 末位置：{c / r.Header.ActualRateHz:G9} / {d / r.Header.ActualRateHz:G9} s。" : "");
    public bool CanLocateSignalOverload => CanReadSignal && (SignalResult?.Quality?.FirstH1RangeScreenSample ?? SignalResult?.Quality?.FirstOverloadSample) is not null;
    public RelayCommand LocateSignalOverloadCommand { get; private set; } = null!;

    public string SignalTimeReadout => SignalResult is not { } r ? "时域 A / B：计算后可固定原始样本读数。" :
        $"时域 A：{TimeText(SignalTimeA, r)}\n时域 B：{TimeText(SignalTimeB, r)}" +
        (SignalTimeA is { } a && SignalTimeB is { } b ? $"\nB − A：Δt = {b.Seconds - a.Seconds:G9} s · Δ值 = {b.Value - a.Value:G9} {r.Options.CalibrationForChannel().UnitLabel()}" : "");
    public string SignalFrequencyReadout => $"频谱 A：{FrequencyText(SignalFrequencyA)}\n频谱 B：{FrequencyText(SignalFrequencyB)}" +
        (SignalFrequencyA is { } a && SignalFrequencyB is { } b ? $"\nB − A：Δf = {b.FrequencyHz - a.FrequencyHz:G9} Hz · Δ谱值 = {b.Value - a.Value:G9} {SignalSpectrumUnit}" : "");
    private static string TimeText(SignalTimeReading? p, SignalAnalysisResult r) => p is null ? "未设置" :
        $"{p.Seconds:G9} s · {p.Value:G9} {r.Options.CalibrationForChannel().UnitLabel()}（样本 {p.Sample}，原始 {p.Volts:G9} V）";
    private string FrequencyText(SignalFrequencyReading? p) => p is null ? "未设置" : $"{p.FrequencyHz:G9} Hz · {p.Value:G9} {SignalSpectrumUnit}（频点 {p.Bin}）";

    private void InitializeSignalReadings()
    {
        signalCursorMode = SignalCursorModes[0];
        LocateSignalOverloadCommand = new(() => _ = LocateSignalOverloadAsync(), () => CanLocateSignalOverload);
    }
    private void RefreshSignalPeaks()
    {
        SignalPeaks = []; SelectedSignalPeak = null; SignalPeakError = "";
        if (SignalResult is { } r)
        {
            var b = r.Header.ActualRateHz / 2;
            if (!double.TryParse(signalPeakStart, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) ||
                !string.IsNullOrWhiteSpace(signalPeakEnd) && !double.TryParse(signalPeakEnd, NumberStyles.Float, CultureInfo.InvariantCulture, out b))
                SignalPeakError = "请输入有效搜索频率；终点留空表示奈奎斯特频率。";
            else
            {
                try { SignalPeaks = SignalReadings.FindPeaks(r.Spectrum, signalCurve.Kind, a, b); }
                catch (ArgumentException e) { SignalPeakError = e.Message; }
            }
        }
        Changed(nameof(SignalPeaks)); Changed(nameof(SignalPeakSummary)); Changed(nameof(SignalSpectrumUnit));
    }

    public void ClearSignalReadings()
    {
        CancelSignalReading(); SignalTimeA = SignalTimeB = null; SignalFrequencyA = SignalFrequencyB = null;
        SignalReadingError = ""; SelectedSignalPeak = null; RefreshSignalPeaks(); NotifySignalReadings();
    }
    private void NotifySignalReadings()
    {
        foreach (var name in new[] { nameof(SignalTimeA), nameof(SignalTimeB), nameof(SignalFrequencyA), nameof(SignalFrequencyB), nameof(SignalTimeReadout), nameof(SignalFrequencyReadout),
            nameof(SignalQualitySummary), nameof(SignalQualityRows), nameof(SignalQualityLocations), nameof(CanReadSignal), nameof(CanLocateSignalOverload), nameof(CanLocateSignalPeak) }) Changed(name);
        LocateSignalOverloadCommand?.Refresh(); UpdateSignalTimeMarkers(); UpdateSignalFrequencyMarkers();
    }
    private void CancelSignalReading() { signalReadingGeneration++; signalReadingCancellation?.Cancel(); signalReadingCancellation = null; }

    public Task PinSignalTimeAsync(double seconds, int slot)
    {
        if (!CanReadSignal || signalReader is null || slot is not (1 or 2)) return Task.CompletedTask;
        if (!double.IsFinite(seconds) || seconds < 0 || seconds >= signalReader.DurationSeconds)
        { SignalReadingError = "时间须在原始记录范围内（不含记录终点）。"; return Task.CompletedTask; }
        CancelSignalReading(); SignalReadingError = "";
        var cancel = new CancellationTokenSource(); signalReadingCancellation = cancel;
        var previous = signalReadingTask;
        signalReadingTask = ReadSignalPointAsync(previous, signalReader, SignalResult!, seconds, slot, signalReadingGeneration, cancel);
        return signalReadingTask;
    }
    private async Task ReadSignalPointAsync(Task previous, SignalFileReader reader, SignalAnalysisResult result, double seconds, int slot, long generation, CancellationTokenSource cancel)
    {
        try
        {
            await previous; cancel.Token.ThrowIfCancellationRequested();
            var sample = (long)Math.Clamp(Math.Round(seconds * reader.Header.ActualRateHz, MidpointRounding.AwayFromZero), 0, reader.SampleCount - 1);
            var data = await reader.ReadChannelAsync(result.Options.Channel, sample, 1, cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            if (generation != signalReadingGeneration || !ReferenceEquals(reader, signalReader) || !ReferenceEquals(result, SignalResult) || IsBusy) return;
            var value = data[0] * result.Options.CalibrationForChannel().ScalePerVolt();
            if (!double.IsFinite(value)) throw new ArgumentException("该样本换算后超出计算范围。");
            var reading = new SignalTimeReading(sample, sample / reader.Header.ActualRateHz, data[0], value);
            if (slot == 1) SignalTimeA = reading; else SignalTimeB = reading;
            SignalTimeInput = reading.Seconds.ToString("G17", CultureInfo.InvariantCulture); NotifySignalReadings();
            StatusText = $"时域 {(slot == 1 ? "A" : "B")}：" + TimeText(reading, result);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (IsSignalError(e) || e is ObjectDisposedException)
        { if (generation == signalReadingGeneration) SignalReadingError = "读取游标失败：" + e.Message; }
        finally { if (generation == signalReadingGeneration) signalReadingCancellation = null; cancel.Dispose(); }
    }
    public void PinSignalFrequency(double frequency, int slot)
    {
        if (!CanReadSignal || slot is not (1 or 2)) return;
        try
        {
            var reading = SignalReadings.FrequencyAt(SignalResult!, signalCurve.Kind, frequency);
            if (slot == 1) SignalFrequencyA = reading; else SignalFrequencyB = reading;
            SignalFrequencyInput = reading.FrequencyHz.ToString("G17", CultureInfo.InvariantCulture); SignalReadingError = ""; NotifySignalReadings();
            StatusText = $"频谱 {(slot == 1 ? "A" : "B")}：" + FrequencyText(reading);
        }
        catch (ArgumentException e) { SignalReadingError = e.Message; }
    }
    public async Task PinSignalInputAsync(bool time, int slot)
    {
        if (!double.TryParse(time ? SignalTimeInput : SignalFrequencyInput, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        { SignalReadingError = time ? "请输入时间数值（s）。" : "请输入频率数值（Hz）。"; return; }
        if (time) await PinSignalTimeAsync(value, slot); else PinSignalFrequency(value, slot);
    }
    public async Task LocateSignalOverloadAsync()
    {
        if (!CanLocateSignalOverload || SignalResult is not { Quality: { } q } r || (q.FirstH1RangeScreenSample ?? q.FirstOverloadSample) is not { } sample) return;
        var time = sample / r.Header.ActualRateHz;
        await PinSignalTimeAsync(time, 1);
        if (!ReferenceEquals(r, SignalResult) || !CanReadSignal || SignalTimePlot is not { } plot) return;
        plot.Axes.Single(a => a.Position == AxisPosition.Bottom).Zoom(Math.Max(0, time - 32 / r.Header.ActualRateHz), Math.Min(signalReader!.DurationSeconds, time + 33 / r.Header.ActualRateHz));
        plot.Axes.Single(a => a.Position == AxisPosition.Left).Reset();
        plot.InvalidatePlot(false);
    }

    private void UpdateSignalTimeMarkers()
    {
        if (SignalTimePlot is not { } plot) return;
        foreach (var marker in signalTimeMarkers) plot.Annotations.Remove(marker); signalTimeMarkers.Clear();
        AddMarker(plot, signalTimeMarkers, SignalTimeA?.Seconds, "A", false); AddMarker(plot, signalTimeMarkers, SignalTimeB?.Seconds, "B", true); plot.InvalidatePlot(false);
    }
    private void UpdateSignalFrequencyMarkers()
    {
        if (SignalSpectrumPlot is not { } plot) return;
        foreach (var marker in signalFrequencyMarkers) plot.Annotations.Remove(marker); signalFrequencyMarkers.Clear();
        AddMarker(plot, signalFrequencyMarkers, SignalFrequencyA?.FrequencyHz, "A", false); AddMarker(plot, signalFrequencyMarkers, SignalFrequencyB?.FrequencyHz, "B", true); plot.InvalidatePlot(false);
    }
    private static void AddMarker(PlotModel plot, List<Annotation> markers, double? x, string label, bool dashed)
    {
        if (x is null) return;
        var marker = new LineAnnotation { Type = LineAnnotationType.Vertical, X = x.Value, Text = label, Color = OxyColor.Parse(dashed ? "#B66A12" : "#2458A6"), LineStyle = dashed ? LineStyle.Dash : LineStyle.Solid, StrokeThickness = 1.5 };
        markers.Add(marker); plot.Annotations.Add(marker);
    }
}
