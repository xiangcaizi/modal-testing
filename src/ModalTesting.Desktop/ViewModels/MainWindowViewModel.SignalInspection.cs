using System.Globalization;
using System.IO;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;
using ModalTesting.Storage.Signals;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Axes;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private CancellationTokenSource? signalViewportCancellation;
    private Task signalViewportTask = Task.CompletedTask;
    private long signalViewportGeneration, signalOperationGeneration;
    private double signalVisibleStart, signalVisibleEnd;
    private string signalWaveformDetail = "放大波形可读取原始样本；Shift + 左键拖动选段。";
    private bool signalProcessing, signalCancelRequested, signalViewportLoading, selectSignalOnChart;
    private SignalOperationProgress? signalProgress;
    public bool SelectSignalOnChart { get => selectSignalOnChart; set { if (Set(ref selectSignalOnChart, value) && value) SignalCursorMode = SignalCursorModes[0]; } }
    public bool CanInspectSignal => !IsBusy && HasSignalRecording;
    public bool SignalParametersValid { get; private set; }
    public string SignalStartError { get; private set; } = "";
    public string SignalEndError { get; private set; } = "";
    public string SignalLengthError { get; private set; } = "";
    public string SignalSettingsError { get; private set; } = "";
    public string SignalParameterPreview { get; private set; } = "打开记录后预览分析范围与频率间隔。";
    public string SignalWaveformDetail { get => signalWaveformDetail; private set => Set(ref signalWaveformDetail, value); }
    public bool IsSignalViewportLoading { get => signalViewportLoading; private set => Set(ref signalViewportLoading, value); }
    public bool IsSignalProcessing => signalProcessing;
    public bool SignalCancelRequested => signalCancelRequested;
    public double SignalProgressPercent => signalProgress?.Percent ?? 0;
    public string SignalProgressText => signalCancelRequested ? "正在取消，等待当前读写安全退出…" : signalProgress is { } p
        ? $"{p.Stage} · {p.Percent:F0}% · {p.Completed:N0} / {p.Total:N0} {p.Unit}" : "正在准备…";
    public string SignalVisibleRange => HasSignalRecording ? $"可见 {signalVisibleStart:G7}—{signalVisibleEnd:G7} s" : "尚无波形";
    public RelayCommand UseVisibleSignalRangeCommand { get; private set; } = null!;
    public RelayCommand FocusSignalRangeCommand { get; private set; } = null!;

    private void InitializeSignalInspection()
    {
        UseVisibleSignalRangeCommand = new(() =>
        {
            var axis = SignalTimePlot?.Axes.Single(a => a.Position == AxisPosition.Bottom);
            SelectSignalRange(axis is not null && double.IsFinite(axis.ActualMinimum) ? axis.ActualMinimum : signalVisibleStart,
                axis is not null && double.IsFinite(axis.ActualMaximum) ? axis.ActualMaximum : signalVisibleEnd);
        }, () => CanInspectSignal);
        FocusSignalRangeCommand = new(FocusSignalRange, () => CanInspectSignal && SignalStartError.Length == 0 && SignalEndError.Length == 0);
    }

    private void UpdateSignalParameterPreview()
    {
        SignalStartError = SignalEndError = SignalLengthError = SignalSettingsError = "";
        SignalParametersValid = false;
        if (signalReader is not { } reader)
            SignalParameterPreview = "打开记录后预览分析范围与频率间隔。";
        else
        {
            var startOk = double.TryParse(signalStart, NumberStyles.Float, CultureInfo.InvariantCulture, out var start) && double.IsFinite(start) && start >= 0 && start < reader.DurationSeconds;
            var endOk = double.TryParse(signalEnd, NumberStyles.Float, CultureInfo.InvariantCulture, out var end) && double.IsFinite(end) && end > 0 && end <= reader.DurationSeconds;
            if (!startOk) SignalStartError = $"起点须在 0 至 {reader.DurationSeconds:G7} s 内。";
            if (!endOk) SignalEndError = $"终点须大于 0，且不超过 {reader.DurationSeconds:G7} s。";
            else if (startOk && end <= start) SignalEndError = "终点须大于起点。";
            var lengthOk = int.TryParse(signalLength, NumberStyles.Integer, CultureInfo.InvariantCulture, out var length) && length is >= 256 and <= 65536 && (length & (length - 1)) == 0;
            if (!lengthOk) SignalLengthError = "请输入 256—65536 范围内的 2 次幂。";
            SignalParameterPreview = "修正上方参数后可预览计算范围。";
            if (SignalStartError.Length == 0 && SignalEndError.Length == 0)
            {
                try
                {
                    var range = SignalSampleRange.FromSeconds(start, end, reader.Header.ActualRateHz, reader.SampleCount);
                    if (lengthOk && range.Count < length) SignalLengthError = $"选区仅 {range.Count:N0} 点，需至少 {length:N0} 点；请扩大选区或减小分段点数。";
                    if (lengthOk && SignalLengthError.Length == 0)
                    {
                        var options = new SignalAnalysisOptions(signalChannel, range.Start, range.Count, length, signalOverlap, signalWindow.Kind, signalRemoveMean,
                            SignalCalibrationSet.From(Enumerable.Repeat(Core.Signals.SignalCalibration.Voltage, reader.Header.Channels.Count).ToArray()));
                        var preview = SignalAnalysisPreview.Create(options, reader.Header.ActualRateHz, reader.SampleCount);
                        SignalParameterPreview = $"实际选区 [{preview.StartSeconds:G7}, {preview.EndSeconds:G7}) s · {range.Count:N0} 点\n" +
                            $"频率间隔 Δf = {preview.FrequencySpacingHz:G6} Hz · 每段 {preview.SegmentSeconds:G6} s\n" +
                            $"FFT：仅选区起始一段\nWelch：{preview.AverageCount:N0} 段平均 · 尾部 {preview.UnusedTailSamples:N0} 点不参与谱平均";
                        SignalParametersValid = true;
                    }
                }
                catch (ArgumentException e) { SignalEndError = e.Message; }
            }
            try { SnapshotSignalCalibrations(); }
            catch (ArgumentException e) { SignalSettingsError = e.Message; SignalParametersValid = false; }
        }
        foreach (var name in new[] { nameof(SignalStartError), nameof(SignalEndError), nameof(SignalLengthError), nameof(SignalSettingsError), nameof(SignalParameterPreview), nameof(SignalParametersValid) }) Changed(name);
        UpdateSignalSelectionOverlay();
    }

    public void SelectSignalRange(double start, double end)
    {
        if (!CanInspectSignal || !double.IsFinite(start) || !double.IsFinite(end)) return;
        var a = Math.Clamp(Math.Min(start, end), 0, signalReader!.DurationSeconds);
        var b = Math.Clamp(Math.Max(start, end), 0, signalReader.DurationSeconds);
        try
        {
            var range = SignalSampleRange.FromSeconds(a, b, signalReader.Header.ActualRateHz, signalReader.SampleCount);
            // Explicit range actions are compared as samples, just like the analyzer. A sub-sample drag
            // or "use full record" on the current range must not erase spectra, readouts or zoom.
            if (SignalStartError.Length == 0 && SignalEndError.Length == 0 &&
                double.TryParse(signalStart, NumberStyles.Float, CultureInfo.InvariantCulture, out var currentStart) &&
                double.TryParse(signalEnd, NumberStyles.Float, CultureInfo.InvariantCulture, out var currentEnd) &&
                range == SignalSampleRange.FromSeconds(currentStart, currentEnd, signalReader.Header.ActualRateHz, signalReader.SampleCount)) return;
            signalStart = (range.Start / signalReader.Header.ActualRateHz).ToString("G17", CultureInfo.InvariantCulture);
            signalEnd = (range.End / signalReader.Header.ActualRateHz).ToString("G17", CultureInfo.InvariantCulture);
            Changed(nameof(SignalStartSeconds)); Changed(nameof(SignalEndSeconds)); InvalidateSignalResult();
        }
        catch (ArgumentException) { SignalWaveformDetail = "选区不足一个样本，请扩大拖动范围。"; }
    }

    private void UpdateSignalSelectionOverlay()
    {
        if (SignalTimePlot is not { } plot) return;
        plot.Annotations.Clear();
        if (signalReader is not null && SignalStartError.Length == 0 && SignalEndError.Length == 0 &&
            double.TryParse(signalStart, CultureInfo.InvariantCulture, out var a) && double.TryParse(signalEnd, CultureInfo.InvariantCulture, out var b))
        {
            var range = SignalSampleRange.FromSeconds(a, b, signalReader.Header.ActualRateHz, signalReader.SampleCount);
            plot.Annotations.Add(new RectangleAnnotation { MinimumX = range.Start / signalReader.Header.ActualRateHz, MaximumX = range.End / signalReader.Header.ActualRateHz,
                Fill = OxyColor.FromAColor(24, OxyColor.Parse("#2458A6")), Stroke = OxyColor.Parse("#2458A6"), StrokeThickness = 1, Layer = AnnotationLayer.BelowSeries });
        }
        UpdateSignalTimeMarkers(); plot.InvalidatePlot(false);
    }

    private void PrepareSignalTimePlot(double? start = null, double? end = null)
    {
        if (SignalTimePlot is null || signalReader is null) return;
        if (start.HasValue) signalVisibleStart = start.Value;
        if (end.HasValue) signalVisibleEnd = end.Value;
        var axis = SignalTimePlot.Axes.Single(a => a.Position == AxisPosition.Bottom);
        axis.Minimum = signalVisibleStart; axis.Maximum = Math.Max(signalVisibleEnd, signalVisibleStart + 1 / signalReader.Header.ActualRateHz);
        axis.AbsoluteMinimum = 0; axis.AbsoluteMaximum = Math.Max(signalReader.DurationSeconds, 1 / signalReader.Header.ActualRateHz);
        axis.MinimumRange = 1 / signalReader.Header.ActualRateHz;
        Changed(nameof(SignalVisibleRange)); UpdateSignalSelectionOverlay();
    }

    private void FocusSignalRange()
    {
        if (signalReader is null || SignalTimePlot is null) return;
        var range = SignalSampleRange.FromSeconds(double.Parse(signalStart, CultureInfo.InvariantCulture), double.Parse(signalEnd, CultureInfo.InvariantCulture), signalReader.Header.ActualRateHz, signalReader.SampleCount);
        SignalTimePlot.Axes.Single(a => a.Position == AxisPosition.Bottom).Zoom(range.Start / signalReader.Header.ActualRateHz, range.End / signalReader.Header.ActualRateHz);
        SignalTimePlot.InvalidatePlot(false);
    }

    public Task RefreshSignalViewportAsync(double start, double end, int width)
    {
        if (!CanInspectSignal || SignalTimePlot is null || !double.IsFinite(start) || !double.IsFinite(end)) return Task.CompletedTask;
        start = Math.Clamp(start, 0, signalReader!.DurationSeconds); end = Math.Clamp(end, 0, signalReader.DurationSeconds);
        if (end <= start) return Task.CompletedTask;
        var axis = SignalTimePlot.Axes.Single(a => a.Position == AxisPosition.Bottom);
        if (axis.ActualMinimum != start || axis.ActualMaximum != end) axis.Zoom(start, end);
        signalVisibleStart = start; signalVisibleEnd = end; Changed(nameof(SignalVisibleRange));
        CancelSignalViewport();
        var cancel = new CancellationTokenSource(); signalViewportCancellation = cancel;
        var generation = signalViewportGeneration;
        var previous = signalViewportTask;
        signalViewportTask = LoadSignalViewportAsync(previous, signalReader, SignalTimePlot, SignalResult, start, end, Math.Clamp(width, 160, 4096) * 2, generation, cancel);
        return signalViewportTask;
    }

    private async Task LoadSignalViewportAsync(Task previous, SignalFileReader reader, PlotModel plot, SignalAnalysisResult? result,
        double start, double end, int budget, long generation, CancellationTokenSource cancel)
    {
        IsSignalViewportLoading = true; SignalWaveformDetail = "正在读取可见范围…";
        try
        {
            await previous;
            cancel.Token.ThrowIfCancellationRequested();
            var first = Math.Max(0, (long)Math.Floor(start * reader.Header.ActualRateHz) - 1);
            var last = Math.Min(reader.SampleCount, (long)Math.Ceiling(end * reader.Header.ActualRateHz) + 1);
            if (last <= first) return;
            var channels = result is null ? Enumerable.Range(0, reader.Header.Channels.Count).ToArray() : new[] { result.Options.Channel };
            var scale = result?.Options.CalibrationForChannel().ScalePerVolt() ?? 1;
            var unit = result?.Options.CalibrationForChannel().UnitLabel() ?? "V";
            var waves = await Task.Run(async () =>
            {
                var output = new List<SignalWaveform>();
                foreach (var channel in channels)
                {
                    cancel.Token.ThrowIfCancellationRequested();
                    if (result is null && first == 0 && last == reader.SampleCount && last > budget)
                        output.Add(new(reader.Overview(channel), 0, last, false));
                    else output.Add(await new SignalWaveformReader().ReadAsync(reader, channel, first, last - first, budget, scale, cancel.Token));
                }
                return output;
            }, cancel.Token);
            if (generation != signalViewportGeneration || plot != SignalTimePlot || cancel.IsCancellationRequested) return;
            plot.Series.Clear();
            for (var i = 0; i < channels.Length; i++)
            {
                var line = new ViewportLineSeries { Title = reader.Header.Channels[channels[i]].Name, Color = SignalChannelColor(channels[i]),
                    LineStyle = channels[i] % 2 == 0 ? LineStyle.Solid : LineStyle.Dash, StrokeThickness = 1.2,
                    MarkerType = waves[i].IsRaw && waves[i].SampleCount <= 128 ? MarkerType.Circle : MarkerType.None, MarkerSize = 2 };
                SignalTimePlots.ConfigureTracker(line, unit);
                line.Points.AddRange(waves[i].Points.Select(p => new DataPoint(p.Seconds, p.Value))); plot.Series.Add(line);
            }
            plot.Title = waves[0].IsRaw ? "可见区间 · 原始样本逐点显示" : "可见区间 · 均匀时间分区极值概览";
            SignalWaveformDetail = waves[0].IsRaw ? $"{last - first:N0} 个原始样本/通道 · 光标读取样本值（{unit}）" : $"{last - first:N0} 个样本/通道 → 至多 {waves.Max(w => w.Points.Count):N0} 个极值绘图点 · 继续放大可看原始样本";
            // Preserve the user's horizontal zoom while allowing the vertical axis to fit the visible data.
            plot.InvalidatePlot(true);
        }
        catch (OperationCanceledException) { if (generation == signalViewportGeneration) SignalWaveformDetail = "已取消波形读取。"; }
        catch (Exception e) when (IsSignalError(e) || e is ObjectDisposedException)
        { if (generation == signalViewportGeneration) SignalWaveformDetail = "波形读取失败：" + e.Message; }
        finally
        {
            if (generation == signalViewportGeneration) { IsSignalViewportLoading = false; signalViewportCancellation = null; }
            cancel.Dispose();
        }
    }

    public void CancelSignalViewport()
    {
        signalViewportGeneration++; signalViewportCancellation?.Cancel(); signalViewportCancellation = null; IsSignalViewportLoading = false;
    }
    private void ReleaseSignalReader()
    {
        RememberSignalPlots();
        signalSpectrumViewport.Attach(null, []);
        signalComparisonViewport.Attach(null, []); signalComparisonInputs = [];
        CancelSignalViewport(); CancelSignalReading();
        var old = signalReader; signalReader = null;
        ResetFrequencyDraft();
        if (old is null) return;
        var pending = Task.WhenAll(signalViewportTask, signalReadingTask);
        if (pending.IsCompleted) old.Dispose();
        else _ = DisposeAfterReadAsync(pending, old);
    }
    private static async Task DisposeAfterReadAsync(Task task, SignalFileReader reader)
    {
        try { await task.ConfigureAwait(false); }
        finally { reader.Dispose(); }
    }

    private IProgress<SignalOperationProgress> BeginSignalProgress(string stage)
    {
        CancelSignalViewport(); CancelSignalReading();
        var generation = ++signalOperationGeneration;
        signalProcessing = true; signalCancelRequested = false; signalProgress = new(stage, 0, 0, ""); NotifySignalProgress();
        return new Progress<SignalOperationProgress>(p => { if (generation == signalOperationGeneration && signalProcessing) { signalProgress = p; NotifySignalProgress(); } });
    }
    private void EndSignalProgress()
    {
        signalOperationGeneration++; signalProcessing = false; signalCancelRequested = false; NotifySignalProgress();
    }
    private void NotifySignalProgress()
    {
        foreach (var name in new[] { nameof(IsSignalProcessing), nameof(SignalCancelRequested), nameof(SignalProgressPercent), nameof(SignalProgressText), nameof(CanCancelSignalProcessing) }) Changed(name);
    }
}
