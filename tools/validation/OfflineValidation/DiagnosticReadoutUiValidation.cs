using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Series;

internal static partial class Program
{
    private static async Task ShowDiagnosticTracker(Window window, OxyPlot.Wpf.PlotView view, int seriesIndex = 0)
    {
        var line = (LineSeries)view.Model.Series[seriesIndex];
        var points = line.Points.Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y)).ToArray();
        var a = points[points.Length / 2 - 1]; var b = points[points.Length / 2];
        var hit = line.GetNearestPoint(line.Transform(new DataPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2)), true)
            ?? line.GetNearestPoint(line.Transform(a), false);
        Require(hit is not null && line.Points.Contains(hit.DataPoint), "Diagnostic tracker invented a frequency bin");
        Require(hit!.Text.Contains("Hz") && hit.Text.Contains(view.Model.Axes[1].Title.Contains("相位") ? "°" : "m/N"), "Diagnostic tracker unit missing");
        ((IPlotView)view).ShowTracker(hit);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        var label = Descendants(view).OfType<TextBlock>().Single(t => t.IsVisible && t.Text.Trim() == hit.Text.Trim());
        var rect = label.TransformToAncestor(window).TransformBounds(new Rect(label.RenderSize));
        Require(rect.Left >= 0 && rect.Top >= 0 && rect.Right <= window.ActualWidth && rect.Bottom <= window.ActualHeight, "Diagnostic tracker clipped");
    }

    private static async Task ValidateDiagnosticReadouts()
    {
        var output = Path.GetFullPath("artifacts/validation/diagnostic-readouts/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware); var images = new List<string>();
        try
        {
            foreach (var shared in new[] { false, true })
            {
                var items = NoisySharedFixture.Create(.001); var path = Path.Combine(output, shared ? "shared.mtproj" : "single.mtproj");
                await new ProjectStore().SaveFileAsync(path, shared ? new(items, items[0].Definition.Id) : new([items[1]], items[1].Definition.Id));
                Require(await vm.OpenProjectAsync(path), vm.ErrorMessage);
                if (shared) { vm.UseSharedAdvanced = true; vm.SharedReferenceConfirmed = true; vm.SharedHighOrder = "20"; await vm.ScanSharedAdvancedAsync(); }
                else { vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced); vm.AdvancedHighOrder = "20"; await vm.RunAnalysisAsync(); }
                Require(!vm.HasError, vm.ErrorMessage);
                if (shared) vm.SharedCandidate = vm.SharedAdvancedRows.First(r => r.Review?.Channels.Count > 0);
                else vm.AdvancedCandidate = vm.AdvancedRows.First(r => r.SingleReview is not null);
                foreach (var curve in vm.Curves.Take(shared ? 1 : 4))
                {
                    vm.CandidateCurve = curve;
                    var plots = shared ? new[] { vm.SharedCandidateLocalPlot! } : new[] { vm.SingleCandidateLocalPlot!, vm.CandidateDiagnosticPlot!, vm.SingleChainLocalPlot! };
                    foreach (var (plot, index) in plots.Select((p, i) => (p, i)))
                    {
                        var view = new OxyPlot.Wpf.PlotView { Model = plot }; var window = new Window { Content = view }; PrepareOffscreen(window);
                        try
                        {
                            window.Show();
                            foreach (var width in new[] { 1200, 760 })
                            {
                                var file = Path.Combine(output, $"{(shared ? "shared" : "single")}-{curve.Kind}-{index}-{width}.png");
                                await RenderVersionWindow(window, file, width, 600);
                                await ShowDiagnosticTracker(window, view);
                                await RenderVersionWindow(window, file, width, 600); images.Add(file);
                                ((IPlotView)view).HideTracker();
                            }
                        }
                        finally { view.Model = null; window.Content = null; window.Close(); }
                    }
                }
            }
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new
            { Status = "passed", HardwareCalls = hardware.Calls, BindingErrors = errors.Messages, Screenshots = images,
              TrackerReadsStoredBins = true, UnitsVisible = true, TrackerInsideWindow = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Diagnostic readouts UI passed: " + output);
        }
        finally { vm.DisposeSignals(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
    }
}
