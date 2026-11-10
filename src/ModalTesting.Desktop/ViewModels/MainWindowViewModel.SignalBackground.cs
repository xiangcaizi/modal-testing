using System.Globalization;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;
using ModalTesting.Storage.Projects;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed record SignalBackgroundRow(string Metric, string Current, string Baseline);

public sealed partial class MainWindowViewModel
{
    private SignalBackgroundState backgroundState = new(null);
    private SignalAnalysisResult? backgroundReferenceResult;
    private string backgroundMinimum = "47", backgroundMaximum = "53", backgroundError = "";
    public string BackgroundMinimum { get => backgroundMinimum; set { if (!IsBusy && Set(ref backgroundMinimum, value)) BackgroundBandEdited(); } }
    public string BackgroundMaximum { get => backgroundMaximum; set { if (!IsBusy && Set(ref backgroundMaximum, value)) BackgroundBandEdited(); } }
    public string BackgroundError => backgroundError;
    public string BackgroundBandSummary => $"诊断频段 {backgroundMinimum}—{backgroundMaximum} Hz · 点击调整";
    public SignalBackgroundReference? BackgroundReference => backgroundState.Reference;
    public SignalBackgroundMetrics? BackgroundMetrics { get; private set; }
    public SignalBackgroundComparison? BackgroundComparison { get; private set; }
    public IReadOnlyList<SignalBackgroundRow> BackgroundRows { get; private set; } = [];
    public IReadOnlyList<SignalBackgroundCheck> BackgroundChecks => BackgroundComparison?.Checks ?? [];
    public PlotModel? BackgroundPlot { get; private set; }
    public bool CanSetBackgroundReference => CanExportSignal && SignalResult?.Quality is not null;
    public bool CanLoadBackgroundReference => !IsBusy && BackgroundReference is not null;
    public bool CanExportBackground => CanExportSignal && BackgroundMetrics is not null && backgroundError.Length == 0;
    public string BackgroundReferenceSummary
    {
        get
        {
            if (BackgroundReference is not { } reference) return "尚未设置基线。先计算一段确认静置的信号，再设为基线；随后打开待比较记录并计算。";
            var record = ProjectSignalRecords.FirstOrDefault(r => r.Value.Record.Id == reference.RecordId)?.Value;
            var rate = record?.Record.RateHz ?? backgroundReferenceResult?.Header.ActualRateHz ?? 1;
            var input = backgroundReferenceResult?.Header.Channels[reference.Options.Channel];
            return $"静置基线：{record?.Name ?? reference.RecordId.ToString()} · {(input is null ? "通道 " + (reference.Options.Channel + 1) : input.Name + " / " + input.PhysicalChannel)} · " +
                $"[{reference.Options.StartSample / rate:G7}, {(reference.Options.StartSample + reference.Options.SampleCount) / rate:G7}) s\n" +
                (backgroundReferenceResult is null ? "参数已恢复，点击“载入基线”校验原始文件并复算。" : "基线结果已固定；改变当前选段不会改变基线。Ctrl+S 保存基线和原始记录。");
        }
    }
    public string BackgroundSummary => BackgroundMetrics is not { } metrics ? "先计算当前选段；本页复用左侧 FFT / Welch 参数。"
        : string.Join("\n", metrics.Notes) + (BackgroundReference is null ? "\n尚无基线，不判断背景变化。" :
            backgroundReferenceResult is null ? "\n基线尚未载入，不显示比较结论。" : BackgroundComparison is { } comparison ?
                comparison.Compatible ? "\n元数据与基础条件可比较；仍须自行确认两次均处于静置、安装和环境条件可比。负变化率表示背景较低，不代表测量精度已验证。"
                : "\n存在待核对条件，仅并列展示；不计算变化率。展开“比较条件”查看原因。" : "");
    public string BackgroundChangeSummary => BackgroundComparison is { Compatible: true } c
        ? $"交流 RMS 变化：{Percent(c.AcRmsChangePercent)} · 频段 RMS 变化：{Percent(c.BandRmsChangePercent)}（相对基线）"
        : "变化率：—（无可比基线）";

    public void SetBackgroundReference()
    {
        if (!CanSetBackgroundReference || SignalResult is not { } result) return;
        AddCurrentSignalToProject();
        if (!ProjectSignalRecords.Any(r => r.Value.Record.Id == result.Header.Id)) return;
        backgroundState = backgroundState with { Reference = new(result.Header.Id, result.Options) };
        backgroundReferenceResult = result;
        MarkWorkbenchChanged(); RefreshBackground();
        StatusText = "已将当前计算选段设为静置基线。打开另一记录并计算即可比较；Ctrl+S 保存到工程。";
    }
    public void ClearBackgroundReference()
    {
        if (IsBusy) return;
        backgroundState = backgroundState with { Reference = null }; backgroundReferenceResult = null;
        MarkWorkbenchChanged(); RefreshBackground();
    }
    public async Task LoadBackgroundReferenceAsync()
    {
        if (!CanLoadBackgroundReference || BackgroundReference is not { } reference) return;
        var entry = ProjectSignalRecords.FirstOrDefault(r => r.Value.Record.Id == reference.RecordId)?.Value;
        if (entry is null) { backgroundError = "基线记录已移除，请重新设置。"; RefreshBackground(); return; }
        using var cancel = new CancellationTokenSource(); signalCancellation = cancel; IsBusy = true; ErrorMessage = "";
        var progress = BeginSignalProgress("校验并复算静置基线");
        try
        {
            var computed = await Task.Run(async () =>
            {
                using var reader = await ProjectStore.OpenArchivedSignalAsync(entry, cancel.Token);
                return await new SignalAnalyzer().AnalyzeAsync(reader, reference.Options, cancel.Token, progress);
            });
            cancel.Token.ThrowIfCancellationRequested(); backgroundReferenceResult = computed;
            StatusText = "静置基线已复算；当前记录与分析设置保持不变。";
        }
        catch (OperationCanceledException) { StatusText = "已取消载入基线。"; }
        catch (Exception e) when (IsSignalError(e))
        { backgroundReferenceResult = null; ErrorMessage = "无法载入基线：" + e.Message + " 请在工程概览定位原记录，或重新设置基线。"; }
        finally { signalCancellation = null; EndSignalProgress(); IsBusy = false; RefreshBackground(); }
    }
    private void BackgroundBandEdited()
    {
        if (TryBackgroundBand(out var band) && (backgroundState.MinimumHz != band.MinimumHz || backgroundState.MaximumHz != band.MaximumHz))
        {
            backgroundState = backgroundState with { MinimumHz = band.MinimumHz, MaximumHz = band.MaximumHz };
            MarkWorkbenchChanged();
        }
        RefreshBackground();
    }
    private bool TryBackgroundBand(out SignalFrequencyBand band)
    {
        band = new(0, 1);
        if (!double.TryParse(backgroundMinimum, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) ||
            !double.TryParse(backgroundMaximum, NumberStyles.Float, CultureInfo.InvariantCulture, out var b) ||
            !double.IsFinite(a) || !double.IsFinite(b) || a < 0 || a >= b || b > 51200) return false;
        band = new(a, b); return true;
    }
    private void RestoreBackground(SignalBackgroundState? state)
    {
        backgroundState = state ?? new(null); backgroundReferenceResult = null;
        backgroundMinimum = backgroundState.MinimumHz.ToString("G17", CultureInfo.InvariantCulture);
        backgroundMaximum = backgroundState.MaximumHz.ToString("G17", CultureInfo.InvariantCulture);
        Changed(nameof(BackgroundMinimum)); Changed(nameof(BackgroundMaximum)); RefreshBackground();
    }
    private void RefreshBackground()
    {
        BackgroundMetrics = null; BackgroundComparison = null; BackgroundRows = []; BackgroundPlot = null; backgroundError = "";
        if (!TryBackgroundBand(out var band)) backgroundError = "频段须为 0—51200 Hz 内的数值，终点大于起点；修正前不使用旧结果，保存工程保留上次有效频段。";
        else if (SignalResult is { } result)
        {
            try
            {
                BackgroundMetrics = SignalBackgroundAnalyzer.Calculate(result, band);
                SignalBackgroundMetrics? referenceMetrics = null;
                if (backgroundReferenceResult is { } reference)
                {
                    try
                    {
                        referenceMetrics = SignalBackgroundAnalyzer.Calculate(reference, band);
                        BackgroundComparison = SignalBackgroundAnalyzer.Compare(result, reference, BackgroundMetrics, referenceMetrics);
                    }
                    catch (ArgumentException e) { backgroundError = "基线频段不可用：" + e.Message; }
                }
                var current = BackgroundMetrics; var baseline = referenceMetrics;
                BackgroundRows = [
                    new("交流 RMS · 原始电压", Micro(current.AcRmsVolts), baseline is null ? "—" : Micro(baseline.AcRmsVolts)),
                    new("交流 RMS · 换算值", Value(current.AcRms, current.Unit), baseline is null ? "—" : Value(baseline.AcRms, baseline.Unit)),
                    new("频段 RMS · 原始电压", Micro(current.BandRmsVolts), baseline is null ? "—" : Micro(baseline.BandRmsVolts)),
                    new("频段 RMS · 换算值", Value(current.Band.Rms, current.Unit), baseline is null ? "—" : Value(baseline.Band.Rms, baseline.Unit)),
                    new("频段功率 / 全谱功率", Percent(current.Band.SharePercent), baseline is null ? "—" : Percent(baseline.Band.SharePercent)),
                    new("最高 PSD 频点（不含 DC）", current.DominantHz is { } hz ? Value(hz, "Hz") : "—", baseline?.DominantHz is { } bhz ? Value(bhz, "Hz") : "—"),
                    new("频段实际频点范围", Grid(current), baseline is null ? "—" : Grid(baseline))];
                BackgroundPlot = NewSignalPlot("原始电压 PSD · 基线与当前", "频率 (Hz)", "PSD (μV²/Hz)");
                BackgroundPlot.Legends.Add(new Legend());
                AddBackgroundCurve(result, "当前", SignalChannelColor(0), LineStyle.Solid);
                if (backgroundReferenceResult is { } other) AddBackgroundCurve(other, "静置基线", SignalChannelColor(1), LineStyle.Dash);
                BackgroundPlot.Annotations.Add(new RectangleAnnotation { MinimumX = band.MinimumHz, MaximumX = band.MaximumHz,
                    Fill = OxyColor.FromAColor(24, SignalChannelColor(0)), Layer = AnnotationLayer.BelowSeries });
                BackgroundPlot.Axes[0].Minimum = 0;
                BackgroundPlot.Axes[0].Maximum = Math.Min(result.Header.ActualRateHz / 2, Math.Max(200, band.MaximumHz * 2));
            }
            catch (ArgumentException e) { backgroundError = e.Message; }
        }
        foreach (var name in new[] { nameof(BackgroundReference), nameof(BackgroundReferenceSummary), nameof(BackgroundMetrics), nameof(BackgroundComparison),
            nameof(BackgroundRows), nameof(BackgroundChecks), nameof(BackgroundPlot), nameof(BackgroundError), nameof(BackgroundSummary), nameof(BackgroundChangeSummary), nameof(BackgroundBandSummary) }) Changed(name);
        RefreshBackgroundAccess();
    }
    private void RefreshBackgroundAccess()
    {
        Changed(nameof(CanSetBackgroundReference)); Changed(nameof(CanLoadBackgroundReference)); Changed(nameof(CanExportBackground));
    }
    private void AddBackgroundCurve(SignalAnalysisResult result, string title, OxyColor color, LineStyle style)
    {
        var scale = result.Options.CalibrationForChannel().ScalePerVolt();
        var line = new LineSeries { Title = title, Color = color, LineStyle = style, StrokeThickness = 1.3 };
        line.Points.AddRange(result.Spectrum.Select(p => new DataPoint(p.FrequencyHz, p.PowerDensity / scale / scale * 1e12)));
        BackgroundPlot!.Series.Add(line);
    }
    private static string Value(double value, string unit) => value.ToString("G5", CultureInfo.InvariantCulture) + " " + unit;
    private static string Micro(double value) => Value(value * 1e6, "μV");
    private static string Percent(double? value) => value is { } v ? v.ToString("F2", CultureInfo.InvariantCulture) + " %" : "—";
    private static string Grid(SignalBackgroundMetrics value) => $"{value.Band.FirstHz:G6}—{value.Band.LastHz:G6} Hz · {value.Band.BinCount} 点";
}
