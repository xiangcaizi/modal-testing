using OxyPlot;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

internal static class ModalCandidateSelection
{
    internal const string InspectedChainTitle = "当前查看的链";

    internal static void ConfigureLegend(PlotModel plot)
    {
        plot.IsLegendVisible = true;
        plot.Legends.Clear();
        plot.Legends.Add(new Legend
        {
            LegendPosition = LegendPosition.TopCenter, LegendPlacement = LegendPlacement.Outside,
            LegendOrientation = LegendOrientation.Horizontal, LegendFontSize = 12,
            LegendPadding = 4, LegendMargin = 6, LegendItemSpacing = 10
        });
    }

    // Only explicit scan links identify a chain. Frequency proximity is not a selection rule.
    internal static void ReplaceRepresentative<T>(IEnumerable<T> rows, T selected,
        Func<T, string> key, Func<T, string?> previous, Func<T, bool> included, Action<T, bool> setIncluded)
        where T : class
    {
        if (!included(selected)) return;
        var map = rows.ToDictionary(key);
        bool Ancestor(T child, string ancestor)
        {
            var visited = new HashSet<string>();
            while (previous(child) is { } prior && visited.Add(prior) && map.TryGetValue(prior, out child!))
                if (prior == ancestor) return true;
            return false;
        }
        foreach (var other in map.Values.Where(r => !ReferenceEquals(r, selected) && included(r)).ToArray())
            if (Ancestor(selected, key(other)) || Ancestor(other, key(selected))) setIncluded(other, false);
    }

    internal static string Summary(IEnumerable<string> draft, IEnumerable<string> calculated)
    {
        var selected = draft.ToHashSet(); var result = calculated.ToHashSet();
        return $"已选入 {selected.Count} 个候选 · 已计算 {result.Count} 个模态" +
            (selected.SetEquals(result) ? "" : " · 选择有修改，待计算");
    }

    internal static void ConfigureTracker(XYAxisSeries series, bool polynomial = false, bool groupCenter = false)
    {
        // Scan chains link discrete model orders, not an interpolated family of identified poles.
        if (series is LineSeries line) line.CanTrackerInterpolatePoints = false;
        series.TrackerFormatString = "{0}\n" + (groupCenter ? "组中心频率" : "频率") + ": {2:G12} Hz\n" +
            (polynomial ? "多项式次数" : "模型阶次") + ": {4:0}";
    }

    internal static void ConfigureOrderTrendTracker(XYAxisSeries series, bool damping)
    {
        if (series is LineSeries line) line.CanTrackerInterpolatePoints = false;
        series.TrackerFormatString = "{0}\n模型阶次: {2:0}\n" + (damping ? "阻尼: {4:G12} %" : "频率: {4:G12} Hz");
    }

    internal static ScatterSeries SelectedSeries(IEnumerable<(double Frequency, double Order)> points, bool polynomial = false)
    {
        var series = new ScatterSeries { Title = "已选入计算", Tag = "included-poles", MarkerType = MarkerType.Square,
            MarkerSize = 6, MarkerFill = OxyColors.Transparent, MarkerStroke = OxyColor.Parse("#2458A6"), MarkerStrokeThickness = 2 };
        ConfigureTracker(series, polynomial);
        foreach (var point in points) series.Points.Add(new(point.Frequency, point.Order));
        return series;
    }

    internal static void RefreshSelectedSeries(PlotModel plot, IEnumerable<(double Frequency, double Order)> points)
    {
        foreach (var old in plot.Series.Where(s => Equals(s.Tag, "included-poles")).ToArray()) plot.Series.Remove(old);
        var selected = SelectedSeries(points);
        var chain = plot.Series.FirstOrDefault(s => Equals(s.Tag, "candidate-chain"));
        // Keep legend order stable when alternating between inspection and inclusion.
        if (chain is null) plot.Series.Add(selected);
        else plot.Series.Insert(plot.Series.IndexOf(chain), selected);
        plot.InvalidatePlot(false);
    }
}
