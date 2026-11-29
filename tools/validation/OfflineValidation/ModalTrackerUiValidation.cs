using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop.Views;
using OxyPlot;
using OxyPlot.Series;

internal static partial class Program
{
    private static async Task ValidateModalTracker(ModalComparisonWindow window, string prefix, string output, List<string> images)
    {
        var selector = Descendants(window).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "联动曲线形式");
        foreach (var form in new[] { "相位", "幅值" })
        {
            selector.SelectedItem = form;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            var file = Path.Combine(output, prefix + "-tracker-" + (form == "相位" ? "phase" : "magnitude") + ".png");
            await RenderVersionWindow(window, file, 760, 600);
            var model = window.Model.Cards[0].Primary;
            var view = Descendants(window).OfType<OxyPlot.Wpf.PlotView>().Single(p => ReferenceEquals(p.Model, model));
            var line = (LineSeries)model.Series[0];
            var a = line.Points[240]; var b = line.Points[241];
            var point = line.Transform(new DataPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2));
            var hit = line.GetNearestPoint(point, true) ?? line.GetNearestPoint(point, false);
            Require(hit is not null && line.Points.Contains(hit.DataPoint), "Tracker invented a frequency-bin reading");
            Require(hit!.Text.Contains("频率:") && hit.Text.Contains(form + ":") && hit.Text.Contains(form == "相位" ? "°" : "m/N"), "Tracker quantity or unit missing");
            ((IPlotView)view).ShowTracker(hit);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            await RenderVersionWindow(window, file, 760, 600); images.Add(file);
            Require(Descendants(view).OfType<TextBlock>().Any(t => t.IsVisible && t.Text == hit.Text), "WPF tracker text was not rendered");
            ((IPlotView)view).HideTracker();
        }
    }
}
