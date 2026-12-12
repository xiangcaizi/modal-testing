using System.Globalization;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed record SignalBandRow(SignalBandRegionResult Result)
{
    public string Name => Result.Source.Region.Name;
    public string Unit => Result.Source.Result.Options.CalibrationForChannel().UnitLabel();
    public string PowerUnit => Result.Source.Result.Options.CalibrationForChannel().PowerUnitLabel();
    public double Rms => Result.Power.Rms;
    public double MeanSquare => Result.Power.MeanSquare;
    public string Share => Result.Power.SharePercent is { } value ? value.ToString("G7", CultureInfo.InvariantCulture) + "%" : "—（全频带为零）";
    public string Change => Result.RmsChangePercent is { } value ? (value > 0 ? "+" : "") + value.ToString("G7", CultureInfo.InvariantCulture) + "%" : "—（" + Result.ReferenceStatus + "）";
}

public sealed partial class MainWindowViewModel
{
    private string signalBandMinimum = "0", signalBandMaximum = "";
    private Guid? signalBandReference;
    private SignalFrequencyBand? savedSignalBand;
    private bool refreshingSignalBand;
    private readonly FrequencyPlotViewport signalComparisonViewport = new();
    private SignalAnalysisResult[] signalComparisonInputs = [];
    private object signalComparisonIdentity = new();
    public void ResetSignalComparisonZoom() => signalComparisonViewport.Reset();
    public string SignalBandMinimum { get => signalBandMinimum; set { if (!IsBusy && value is not null && Set(ref signalBandMinimum, value)) SignalBandEdited(); } }
    public string SignalBandMaximum { get => signalBandMaximum; set { if (!IsBusy && value is not null && Set(ref signalBandMaximum, value)) SignalBandEdited(); } }
    public IReadOnlyList<SignalRegionItem> SignalBandReferences => SignalRegions.Where(r => r.Compare).ToArray();
    public Guid? SignalBandReference
    {
        get => signalBandReference;
        set
        {
            if (!IsBusy && !refreshingSignalBand && value is { } id && SignalRegions.Any(r => r.Compare && r.Id == id) && Set(ref signalBandReference, value)) SignalBandEdited();
        }
    }
    public string SignalBandError { get; private set; } = "";
    public string SignalBandStatus { get; private set; } = "先计算勾选区段，再查看频段指标。";
    public SignalBandComparison? SignalBandComparison { get; private set; }
    public IReadOnlyList<SignalBandRow> SignalBandRows { get; private set; } = [];
    public bool CanExpandSignalComparison => SignalComparisonPlot is not null;
    public PlotModel CreateSignalComparisonDetailPlot()
    {
        if (SignalComparisonPlot is not { } source) throw new InvalidOperationException("先计算可比较的区段。");
        var plot = NewSignalPlot(source.Title, source.Axes[0].Title, source.Axes[1].Title);
        plot.Legends.Add(new Legend { LegendPosition = LegendPosition.TopRight });
        foreach (var original in source.Series.OfType<LineSeries>())
        {
            var line = new ViewportLineSeries { Title = original.Title, Color = original.Color, LineStyle = original.LineStyle,
                StrokeThickness = original.StrokeThickness, CanTrackerInterpolatePoints = original.CanTrackerInterpolatePoints,
                TrackerFormatString = original.TrackerFormatString };
            line.Points.AddRange(original.Points); plot.Series.Add(line);
        }
        for (var i = 0; i < source.Axes.Count; i++)
        {
            var axis = source.Axes[i];
            if (double.IsFinite(axis.ActualMinimum) && double.IsFinite(axis.ActualMaximum) && axis.ActualMinimum < axis.ActualMaximum)
                plot.Axes[i].Zoom(axis.ActualMinimum, axis.ActualMaximum);
        }
        foreach (var original in source.Annotations)
        {
            if (original is RectangleAnnotation rectangle) plot.Annotations.Add(new RectangleAnnotation { MinimumX = rectangle.MinimumX, MaximumX = rectangle.MaximumX, Fill = rectangle.Fill, Layer = rectangle.Layer });
            else if (original is LineAnnotation line) plot.Annotations.Add(new LineAnnotation { Type = line.Type, X = line.X, Color = line.Color, LineStyle = line.LineStyle });
        }
        return plot;
    }
    private void RestoreSignalBand(SignalFrequencyBand? band)
    {
        if (signalReader is null)
        {
            signalBandMinimum = "0"; signalBandMaximum = ""; signalBandReference = null; savedSignalBand = null;
            Changed(nameof(SignalBandMinimum)); Changed(nameof(SignalBandMaximum)); return;
        }
        band ??= new(0, signalReader!.Header.ActualRateHz / 2, SignalRegions.FirstOrDefault(r => r.Compare)?.Id);
        signalBandMinimum = band.MinimumHz.ToString("G17", CultureInfo.InvariantCulture);
        signalBandMaximum = band.MaximumHz.ToString("G17", CultureInfo.InvariantCulture);
        signalBandReference = band.ReferenceId; savedSignalBand = band;
        Changed(nameof(SignalBandMinimum)); Changed(nameof(SignalBandMaximum));
    }
    private bool TrySignalBand(out SignalFrequencyBand? band, out string error)
    {
        band = null; error = "";
        if (signalReader is null) { error = "先打开原始记录。"; return false; }
        if (!double.TryParse(signalBandMinimum, NumberStyles.Float, CultureInfo.InvariantCulture, out var minimum) ||
            !double.TryParse(signalBandMaximum, NumberStyles.Float, CultureInfo.InvariantCulture, out var maximum))
        { error = "请输入有效的频段上下限（Hz）。"; return false; }
        try { band = new(minimum, maximum, signalBandReference); band.Validate(signalReader.Header.ActualRateHz); return true; }
        catch (ArgumentException e) { band = null; error = e.Message; return false; }
    }
    private void SignalBandEdited() { RefreshSignalBand(); CaptureSignalDraft(); NotifyRegionEditing(); }
    private void RefreshSignalBand()
    {
        if (refreshingSignalBand) return;
        refreshingSignalBand = true;
        try
        {
            if (signalBandReference is { } id && !SignalRegions.Any(r => r.Compare && r.Id == id)) signalBandReference = null;
            Changed(nameof(SignalBandReferences)); Changed(nameof(SignalBandReference));
            SignalBandComparison = null; SignalBandRows = []; SignalBandStatus = "先计算勾选区段，再查看频段指标。";
            SignalComparisonPlot?.Annotations.Clear();
            if (TrySignalBand(out var band, out var error))
            {
                savedSignalBand = band;
                if (RegionSelectionError(true).Length == 0)
                {
                    try
                    {
                        SignalBandComparison = SignalBandAnalyzer.Compare(ComparedRegions(), band!);
                        SignalBandRows = SignalBandComparison.Rows.Select(r => new SignalBandRow(r)).ToArray();
                        var power = SignalBandComparison.Rows[0].Power;
                        SignalBandStatus = $"实际频点 {power.FirstHz:G9}—{power.LastHz:G9} Hz · {power.BinCount} 点 · Δf = {power.BinWidthHz:G7} Hz。" +
                            (power.IsNarrow ? "频段少于三个频点，请检查频率分辨率。" : "") +
                            "指标始终来自 Welch PSD；占比以全频带 PSD 积分为分母，与完整区段时域 RMS 口径不同。";
                        if (SignalComparisonPlot is { } plot)
                        {
                            plot.Annotations.Add(power.FirstHz == power.LastHz
                                ? new LineAnnotation { Type = LineAnnotationType.Vertical, X = power.FirstHz, Color = OxyColor.Parse("#2458A6"), LineStyle = LineStyle.Dash }
                                : new RectangleAnnotation { MinimumX = power.FirstHz, MaximumX = power.LastHz, Fill = OxyColor.FromAColor(28, OxyColor.Parse("#2458A6")), Layer = AnnotationLayer.BelowSeries });
                        }
                    }
                    catch (ArgumentException e) { error = e.Message; }
                }
                else SignalBandStatus = RegionSelectionError(true);
            }
            SignalBandError = error;
            if (error.Length > 0) SignalBandStatus = "请根据提示修正频段；更改频段不会清除已算区段结果。";
            SignalComparisonPlot?.InvalidatePlot(false);
            foreach (var name in new[] { nameof(SignalBandComparison), nameof(SignalBandRows), nameof(SignalBandError), nameof(SignalBandStatus), nameof(CanExportSignalComparison), nameof(CanSaveSignalRegions) }) Changed(name);
        }
        finally { refreshingSignalBand = false; }
    }

    private (SignalRegionItem Item, SignalAnalysisOptions Options)[] SpectrumSyncOptions()
    {
        if (signalReader is null) throw new ArgumentException("先打开记录。仍使用左侧频谱参数。");
        var chosen = SignalRegions.Where(r => r.Compare).ToArray();
        if (chosen.Length is < 2 or > 4) throw new ArgumentException("勾选 2—4 个区段，再同步左侧频谱参数。");
        if (!int.TryParse(signalLength, NumberStyles.Integer, CultureInfo.InvariantCulture, out var length)) throw new ArgumentException("请填写有效的 FFT 点数。");
        return chosen.Select(item =>
        {
            var options = item.Definition.Options with { SegmentLength = length, Window = signalWindow.Kind, OverlapPercent = signalOverlap, RemoveMean = signalRemoveMean };
            try { options.Validate(signalReader.SampleCount); }
            catch (ArgumentException e) { throw new ArgumentException(item.Name + "：" + e.Message); }
            return (item, options);
        }).ToArray();
    }
    public bool CanSyncSignalSpectrum
    {
        get { if (IsBusy) return false; try { return SpectrumSyncOptions().Any(r => r.Options != r.Item.Definition.Options); } catch (ArgumentException) { return false; } }
    }
    public string SignalSpectrumSyncHint
    {
        get
        {
            try
            {
                var rows = SpectrumSyncOptions(); var count = rows.Count(r => r.Options != r.Item.Definition.Options);
                return $"同步左侧 {signalLength} 点、{signalWindow.Label}、重叠 {signalOverlap}%、{(signalRemoveMean ? "去均值" : "保留均值")}到勾选项；{count} 项参数将改变并需重算。范围、名称与灵敏度保留。";
            }
            catch (ArgumentException e) { return e.Message; }
        }
    }
    public void SyncSignalSpectrum()
    {
        if (!CanSyncSignalSpectrum) return;
        var rows = SpectrumSyncOptions(); // Validate every target before changing any target.
        foreach (var row in rows)
            if (row.Options != row.Item.Definition.Options) row.Item.Replace(row.Item.Definition with { Options = row.Options }, null);
        SignalRegionsChanged(); StatusText = "已同步频谱参数；参数改变的区段已标为待计算。";
    }
}
