using System.Windows;
using ModalTesting.Desktop.ViewModels;
using OxyPlot.Axes;
using OxyPlot.Wpf;

namespace ModalTesting.Desktop.Views;
internal static class PolePlotInteraction
{
    internal static string? Hit(PlotView view, Point point, IEnumerable<AdvancedPoleRow> rows)
    {
        var x = view.Model?.Axes.FirstOrDefault(a => a.Position == AxisPosition.Bottom);
        var y = view.Model?.Axes.FirstOrDefault(a => a.Position == AxisPosition.Left);
        if (x is null || y is null) return null;
        var nearest = rows.Select(r => (Row:r,Distance:Math.Pow(x.Transform(r.Pole.FrequencyHz)-point.X,2)+Math.Pow(y.Transform(r.Pole.Order)-point.Y,2)))
            .OrderBy(p => p.Distance).FirstOrDefault();
        return nearest.Row is not null && nearest.Distance <= 144 ? nearest.Row.Pole.Key : null;
    }
}
