using System.Windows;
using ModalTesting.Desktop.ViewModels;
using OxyPlot.Axes;
using OxyPlot.Wpf;

namespace ModalTesting.Desktop.Views;
internal static class PolePlotInteraction
{
    internal static bool Click(Point? down, Point up) => down is { } start && (up - start).Length <= 4;
    internal static string? Hit(PlotView view, Point point, IEnumerable<AdvancedPoleRow> rows)
        => Hit(view, point, rows.Select(r => (r.Pole.Key, r.Pole.FrequencyHz, (double)r.Pole.Order)));
    internal static string? Hit(PlotView view, Point point, IEnumerable<PolyreferenceCandidateRow> rows)
        => Hit(view, point, rows.Select(r => (r.Pole.Key, r.Pole.FrequencyHz, (double)r.Pole.Degree)));
    private static string? Hit(PlotView view, Point point, IEnumerable<(string Key, double Frequency, double Order)> rows)
    {
        var x = view.Model?.Axes.FirstOrDefault(a => a.Position == AxisPosition.Bottom);
        var y = view.Model?.Axes.FirstOrDefault(a => a.Position == AxisPosition.Left);
        if (x is null || y is null || !view.Model!.PlotArea.Contains(point.X, point.Y)) return null;
        var nearest = rows.Select(r => (Row:r,Distance:Math.Pow(x.Transform(r.Frequency)-point.X,2)+Math.Pow(y.Transform(r.Order)-point.Y,2)))
            .Where(p => double.IsFinite(p.Distance))
            .OrderBy(p => p.Distance).FirstOrDefault();
        return nearest.Row.Key is not null && nearest.Distance <= 144 ? nearest.Row.Key : null;
    }
}
