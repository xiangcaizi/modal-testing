using OxyPlot;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

internal static class ModalCandidateSelection
{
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

    internal static ScatterSeries SelectedSeries(IEnumerable<(double Frequency, double Order)> points)
    {
        var series = new ScatterSeries { Title = "已选入计算", Tag = "included-poles", MarkerType = MarkerType.Square,
            MarkerSize = 6, MarkerFill = OxyColors.Transparent, MarkerStroke = OxyColor.Parse("#2458A6"), MarkerStrokeThickness = 2 };
        foreach (var point in points) series.Points.Add(new(point.Frequency, point.Order));
        return series;
    }
}
