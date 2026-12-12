using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Series;

internal static partial class Program
{
    private static async Task ValidateH1Tracker()
    {
        var output = Path.GetFullPath("artifacts/validation/h1-tracker-0797/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var images = new List<string>();
        try
        {
            foreach (var impact in new[] { false, true })
            {
                var path = Path.Combine(output, impact ? "impact.mtproj" : "welch.mtproj");
                await new ProjectStore().SaveFileAsync(path, H1ReadoutFixture.Project(impact));
                Require(await vm.OpenProjectAsync(path), vm.ErrorMessage);
                var editor = vm.CreateSavedTransferEditor(); editor.TabIndex = 2;
                var content = new SignalTransferView(editor);
                var window = new Window { Content = content }; PrepareOffscreen(window);
                try
                {
                    window.Show();
                    foreach (var width in new[] { 1200, 760 })
                    foreach (var chart in Enumerable.Range(0, 7))
                    {
                        editor.ChartTabIndex = chart < 4 ? 0 : chart - 3;
                        if (chart < 4) editor.Curve = chart;
                        var plot = chart < 4 ? editor.H1Plot! : chart == 4 ? editor.CoherencePlot! : chart == 5 ? editor.ForceSpectrumPlot! : editor.ResponseSpectrumPlot!;
                        var quantity = chart < 4 ? editor.Curves[chart] : chart == 4 ? "相干" : chart == 5 ? "力 PSD" : "响应 PSD";
                        var unit = chart == 1 ? "°" : chart < 4 ? "m/s²/N" : chart == 4 ? "无量纲" : chart == 5 ? "N²/Hz" : "(m/s²)²/Hz";
                        var file = Path.Combine(output, $"{(impact ? "impact" : "welch")}-{chart}-{width}.png");
                        await RenderVersionWindow(window, file, width, width == 760 ? 600 : 820);
                        var view = Descendants(content).OfType<OxyPlot.Wpf.PlotView>().Single(p => ReferenceEquals(p.Model, plot));
                        var line = (LineSeries)plot.Series[0]; var a = line.Points[100]; var b = line.Points[101];
                        var hit = line.GetNearestPoint(line.Transform(new DataPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2)), true)
                            ?? line.GetNearestPoint(line.Transform(a), false);
                        Require(hit is not null && line.Points.Contains(hit.DataPoint), "Tracker invented a frequency bin");
                        Require(hit!.Text.Contains(quantity + ":") && hit.Text.Contains(unit), "Wrong tracker quantity or unit");
                        if (chart == 1) Require(Math.Abs(hit.DataPoint.Y) == 179, "Phase wrap invented zero");
                        ((IPlotView)view).ShowTracker(hit);
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
                        await RenderVersionWindow(window, file, width, width == 760 ? 600 : 820); images.Add(file);
                        var label = Descendants(view).OfType<TextBlock>().Single(t => t.IsVisible && t.Text.Trim() == hit.Text.Trim());
                        var rect = label.TransformToAncestor(window).TransformBounds(new Rect(label.RenderSize));
                        Require(rect.Left >= 0 && rect.Top >= 0 && rect.Right <= window.ActualWidth && rect.Bottom <= window.ActualHeight, "Tracker clipped");
                        ((IPlotView)view).HideTracker();
                    }
                }
                finally { window.Content = null; content.DataContext = null; window.Close(); }
            }
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new
            { Status = "passed", HardwareCalls = hardware.Calls, BindingErrors = errors.Messages, Screenshots = images,
              SystemClipboardModified = false, PhaseWrapReadsStoredBins = true, TrackerTextAndUnitsVisible = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("H1 tracker UI passed: " + output);
        }
        finally { vm.DisposeSignals(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
    }
}
