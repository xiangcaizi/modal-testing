using ModalTesting.Core.Models;
using System.Numerics;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

internal static class CommonModalPlots
{
    public static PlotModel Create(CommonModalSnapshot result, CommonModalChannel channel, string curve,
        CommonModalParameter? mode, CommonModalChannel? original = null, bool residual = false)
        => ModalResultPlots.Create(new(result.Fingerprint, result.MinimumHz, result.MaximumHz, result.Label, []),
            new(channel.Definition, channel.Response, channel.Excitation, channel.Input, channel.Samples, channel.RelativeError, original?.Samples),
            curve, Mode(mode), residual);

    private static ModalPlotMode? Mode(CommonModalParameter? m) => m is null ? null : new(m.Number, m.Key, m.FrequencyHz, m.DampingRatio);
    public static void MarkMode(PlotModel plot, CommonModalParameter? mode, bool showLabel = true) => ModalResultPlots.MarkMode(plot, Mode(mode), showLabel);
}

internal static class ModalResultPlots
{
    internal static PlotModel RefinementReview(string title, AdvancedModalResult baseline,
        IReadOnlyList<FrfSample> refined, RefinementPoleReview mode, IReadOnlyList<double?>? noise)
    {
        var plot = new PlotModel { Title = title, TitleFontSize = 13, DefaultFont = "Microsoft YaHei UI", Background = OxyColors.White };
        plot.Axes.Add(new ModalPlotAxis { Position = AxisPosition.Bottom, Title = "频率 (Hz)", Minimum = mode.MinimumHz, Maximum = mode.MaximumHz });
        plot.Axes.Add(new LogarithmicAxis { Position = AxisPosition.Left, Title = "残差幅值 (m/N，对数)", StringFormat = "G3" });
        plot.Legends.Add(new Legend { LegendPosition = LegendPosition.TopCenter, LegendPlacement = LegendPlacement.Outside, LegendOrientation = LegendOrientation.Horizontal, LegendFontSize = 10 });
        void Add(string name, string quantity, string color, LineStyle style, Func<int, double?> value)
        {
            var line = new ViewportLineSeries { Title = name, Color = OxyColor.Parse(color), LineStyle = style };
            ConfigureTracker(line, quantity);
            for (var k = 0; k < baseline.Band.Count; k++)
                if (baseline.Band[k].FrequencyHz >= mode.MinimumHz && baseline.Band[k].FrequencyHz <= mode.MaximumHz)
                {
                    var y = value(k);
                    // A logarithmic axis cannot display zero. Preserve a gap, never invent a positive floor.
                    line.Points.Add(y is > 0 && double.IsFinite(y.Value) ? new(baseline.Band[k].FrequencyHz, y.Value) : DataPoint.Undefined);
                }
            plot.Series.Add(line);
        }
        Add("原重构残差", "残差幅值", "#B76816", LineStyle.Dash, k => baseline.ResidualSamples[k].Magnitude);
        Add("精修残差", "残差幅值", "#2458A6", LineStyle.Solid, k => (baseline.Band[k].Value - refined[k].Value).Magnitude);
        if (noise is not null) Add("估计噪声标准差", "噪声标准差", "#276B48", LineStyle.Dot, k => noise[k]);
        return plot;
    }

    internal static void ConfigureTracker(LineSeries series, string curve, string unit = "m/N")
    {
        // Read stored frequency bins; interpolating wrapped phase can invent a 0-degree crossing.
        series.CanTrackerInterpolatePoints = false;
        series.TrackerFormatString = "{0}\n频率: {2:G12} Hz\n" + curve + ": {4:G12} " + (curve == "相位" ? "°" : unit);
    }
    internal static double Component(Complex value, string curve) => curve switch
    {
        "相位" => value.Magnitude == 0 ? double.NaN : value.Phase * 180 / Math.PI,
        "实部" => value.Real, "虚部" => value.Imaginary, _ => value.Magnitude
    };
    public static PlotModel Create(ModalPlotSnapshot result, ModalPlotChannel channel, string curve,
        ModalPlotMode? mode, bool residual = false)
    {
        var plot = new PlotModel { Title = residual ? "复数残差幅值" : curve, TitleFontSize = 13,
            DefaultFont = "Microsoft YaHei UI", DefaultFontSize = 11, Background = OxyColors.White };
        plot.Axes.Add(new ModalPlotAxis { Position = AxisPosition.Bottom, Title = "频率 (Hz)",
            Minimum = result.MinimumHz, Maximum = result.MaximumHz, AbsoluteMinimum = result.MinimumHz, AbsoluteMaximum = result.MaximumHz,
            MinimumPadding = 0, MaximumPadding = 0 });
        plot.Axes.Add(new ModalPlotAxis { Position = AxisPosition.Left, Title = residual ? "残差 (m/N)" : curve == "相位" ? "相位 (°)" : curve + " (m/N)" });
        plot.Legends.Add(new Legend { LegendPosition = LegendPosition.TopRight, LegendFontSize = 10 });
        void Add(string name, IEnumerable<FrfSample> samples, OxyColor color, LineStyle style)
        {
            var series = new ViewportLineSeries { Title = name, Color = color, LineStyle = style };
            ConfigureTracker(series, residual ? "残差幅值" : curve);
            foreach (var s in samples) series.Points.Add(new(s.FrequencyHz, residual ? s.Magnitude : Component(s.Value, curve)));
            plot.Series.Add(series);
        }
        IEnumerable<FrfSample> Residual(IReadOnlyList<FrfSample> samples) => channel.Input.Select((s, k) => new FrfSample(s.FrequencyHz, s.Value - samples[k].Value));
        if (!residual) Add("实测", channel.Input, OxyColor.Parse("#2458A6"), LineStyle.Solid);
        Add(result.Label, residual ? Residual(channel.Samples) : channel.Samples, OxyColor.Parse("#B76816"), LineStyle.Dash);
        if (channel.OriginalSamples is { } original) Add("原重构", residual ? Residual(original) : original, OxyColor.Parse("#7651A6"), LineStyle.Dot);
        MarkMode(plot, mode);
        return plot;
    }

    public static void MarkMode(PlotModel plot, ModalPlotMode? mode, bool showLabel = true)
    {
        foreach (var a in plot.Annotations.Where(a => Equals(a.Tag, "result-mode")).ToArray()) plot.Annotations.Remove(a);
        if (mode is not null) plot.Annotations.Add(new LineAnnotation { Tag = "result-mode", Type = LineAnnotationType.Vertical,
            X = mode.FrequencyHz, Color = OxyColor.Parse("#567660"), LineStyle = LineStyle.Dot,
            Text = showLabel ? $"第 {mode.Number} 阶 · {mode.FrequencyHz:G6} Hz" : "", FontSize = 10 });
        plot.InvalidatePlot(false);
    }
}

/// <summary>Links only frequency axes. Each channel keeps its own ordinate and scale.</summary>
internal sealed class LinkedFrequencyPlots : IDisposable
{
    public event EventHandler? RangeChanged;
    private readonly PlotModel[] plots;
    private readonly double low, high;
    private bool linking;
    public (double Low, double High) Range { get; private set; }
    public LinkedFrequencyPlots(IEnumerable<PlotModel> plots, double low, double high)
    {
        this.plots = plots.ToArray(); this.low = low; this.high = high; Range = (low, high);
#pragma warning disable CS0618
        foreach (var plot in this.plots) plot.Axes[0].AxisChanged += Changed;
#pragma warning restore CS0618
    }
    private void Changed(object? sender, AxisChangedEventArgs e)
    {
        if (linking || sender is not Axis axis) return;
        if (e.ChangeType == AxisChangeTypes.Reset) { SetRange(low, high); return; }
        SetRange(axis.ActualMinimum, axis.ActualMaximum);
    }
    public void SetRange(double minimum, double maximum)
    {
        minimum = Math.Max(low, minimum); maximum = Math.Min(high, maximum);
        if (linking || !double.IsFinite(minimum) || !double.IsFinite(maximum) || minimum >= maximum) return;
        linking = true;
        try
        {
            Range = (minimum, maximum);
            foreach (var plot in plots) { plot.Axes[0].Zoom(minimum, maximum); plot.InvalidatePlot(false); }
        }
        finally { linking = false; }
        RangeChanged?.Invoke(this, EventArgs.Empty);
    }
    public void Reset()
    {
        SetRange(low, high);
        foreach (var plot in plots) { plot.Axes[1].Reset(); plot.InvalidatePlot(false); }
    }
    public void Dispose()
    {
#pragma warning disable CS0618
        foreach (var plot in plots) plot.Axes[0].AxisChanged -= Changed;
#pragma warning restore CS0618
    }
}
