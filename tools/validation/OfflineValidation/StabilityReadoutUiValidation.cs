using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Series;

internal static partial class Program
{
    private static async Task ShowStabilityTracker(Window window, OxyPlot.Wpf.PlotView view, bool chain = true)
    {
        TrackerHitResult? hit;
        if (chain)
        {
            var line = view.Model.Series.OfType<LineSeries>().Single(s => Equals(s.Tag, "candidate-chain"));
            Require(line.Points.Count > 1, "Expected a linked chain");
            var a = line.Transform(line.Points[0]); var b = line.Transform(line.Points[1]);
            var mouse = new ScreenPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            hit = line.GetNearestPoint(mouse, true) ?? line.GetNearestPoint(mouse, false);
            Require(hit is not null && line.Points.Contains(hit.DataPoint), "Chain tracker invented an unscanned pole/order");
        }
        else
        {
            var series = view.Model.Series.OfType<ScatterSeries>().Single(s => Equals(s.Tag, "included-poles"));
            var p = series.Points[0]; hit = series.GetNearestPoint(series.Transform(p.X, p.Y), false);
            Require(hit is not null && hit.DataPoint.Equals(new DataPoint(p.X, p.Y)), "Selected marker readout differs");
        }
        Require(hit!.Text.Contains("Hz") && (hit.Text.Contains("模型阶次:") || hit.Text.Contains("多项式次数:")), "Stability tracker lacks quantity labels");
        // In a compact window the plot is scrollable. Mimic scrolling the target into view before reading it.
        view.BringIntoView(new Rect(Math.Max(0, hit.Position.X - 140), Math.Max(0, hit.Position.Y - 65), 280, 130));
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        ((IPlotView)view).ShowTracker(hit); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        var label = Descendants(view).OfType<TextBlock>().Single(t => t.IsVisible && t.Text.Trim() == hit.Text.Trim());
        var rect = label.TransformToAncestor(window).TransformBounds(new Rect(label.RenderSize));
        Require(rect.Left >= 0 && rect.Top >= 0 && rect.Right <= window.ActualWidth && rect.Bottom <= window.ActualHeight, "Stability tracker clipped");
        for (DependencyObject? parent = System.Windows.Media.VisualTreeHelper.GetParent(view); parent is not null; parent = System.Windows.Media.VisualTreeHelper.GetParent(parent))
            if (parent is ScrollContentPresenter viewport)
            {
                var visible = viewport.TransformToAncestor(window).TransformBounds(new Rect(viewport.RenderSize));
                Require(rect.Top >= visible.Top - 1 && rect.Bottom <= visible.Bottom + 1, "Tracker outside the scrolled viewport");
            }
    }

    private static async Task ValidateStabilityReadouts()
    {
        var output = Path.GetFullPath("artifacts/validation/stability-readouts/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware); var images = new List<string>();
        var window = new MainWindow(vm) { ShowActivated = false, ShowInTaskbar = false, Left = -32000, Top = -32000,
            WindowStartupLocation = WindowStartupLocation.Manual, Width = 1200, Height = 820 };
        try
        {
            window.Show();
            for (var method = 0; method < 5; method++)
            {
                var path = Path.Combine(output, $"method-{method}.mtproj");
                await new ProjectStore().SaveFileAsync(path, StabilityReadoutFixture.Create(method));
                Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); vm.SelectedTab = method < 2 ? 2 : 7;
                if (method >= 2) vm.CommonWorkflowStep = 1;
                if (method >= 3) vm.PolyCandidate = method == 4 ? vm.PolyCandidates.Last(r => r.Group?.PreviousKey is not null)
                    : vm.PolyCandidates.Last(r => !r.Pole.RepeatedCluster && r.Pole.PreviousIndex is not null);
                else vm.SelectPole((method == 2 ? vm.SharedAdvancedRows : vm.AdvancedRows).Last(r => r.Pole.PreviousIndex is not null).Pole.Key, method == 2);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
                FrameworkElement panel = method >= 3 ? Descendants(window).OfType<PolyreferencePanel>().Single()
                    : method == 2 ? Descendants(window).OfType<AdvancedSharedPanel>().Single() : Descendants(window).OfType<ModalAnalysisView>().Single();
                var plot = (OxyPlot.Wpf.PlotView)panel.FindName("StabilityPlot");
                foreach (var size in new[] { (1200, 820), (760, 600) })
                {
                    window.Width = size.Item1; window.Height = size.Item2;
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
                    plot.BringIntoView(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
                    foreach (var chain in new[] { true, false })
                    {
                        await ShowStabilityTracker(window, plot, chain);
                        if (method == 4 && chain) Require(plot.Model.Series.OfType<LineSeries>().Single().TrackerFormatString.Contains("组中心频率"), "Repeated group center mislabeled as an individual pole");
                        var shot = Path.Combine(output, $"stability-{method}-{size.Item1}-{(chain ? "chain" : "selected")}.png");
                        await RenderVersionWindow(window, shot, size.Item1, size.Item2); images.Add(shot); ((IPlotView)plot).HideTracker();
                    }
                    Require(!vm.IsDirty, "Reading a pole changed the committed project");
                }
            }
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            File.WriteAllText(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", HardwareCalls = hardware.Calls,
                BindingErrors = errors.Messages, Screenshots = images, Methods = 5, Readouts = "stored candidates, group centers, selected markers" }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Stability readout UI passed: " + output);
        }
        finally { vm.NewProject(); window.Close(); vm.DisposeSignals(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
    }
}
