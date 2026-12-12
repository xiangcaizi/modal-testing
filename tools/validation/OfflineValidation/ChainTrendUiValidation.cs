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
    private static async Task ShowChainTrendTracker(Window window, OxyPlot.Wpf.PlotView view, string key, bool focus = false)
    {
        TrackerHitResult? hit;
        if (focus)
        {
            var series = view.Model.Series.OfType<ScatterSeries>().Single(s => s.YAxisKey == key);
            var p = series.Points.Single(); hit = series.GetNearestPoint(series.Transform(p.X, p.Y), false);
            Require(hit is not null && hit.Text.Contains("当前查看"), "Focused candidate readout not named");
        }
        else
        {
            var line = view.Model.Series.OfType<LineSeries>().Single(s => s.YAxisKey == key);
            Require(line.Points.Count > 1, "No linked orders");
            var a = line.Transform(line.Points[0]); var b = line.Transform(line.Points[1]);
            var mouse = new ScreenPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            hit = line.GetNearestPoint(mouse, true) ?? line.GetNearestPoint(mouse, false);
            Require(hit is not null && line.Points.Contains(hit.DataPoint), "Invented an unscanned order or modal parameter");
        }
        Require(hit!.Text.Contains("模型阶次:") && hit.Text.Contains(key == "frequency" ? "频率:" : "阻尼:") &&
            hit.Text.Contains(key == "frequency" ? "Hz" : "%"), "Trend quantity/unit missing");
        ((IPlotView)view).ShowTracker(hit); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        var text = Descendants(view).OfType<TextBlock>().Single(t => t.IsVisible && t.Text.Trim() == hit.Text.Trim());
        var box = text.TransformToAncestor(window).TransformBounds(new Rect(text.RenderSize));
        Require(box.Left >= 0 && box.Top >= 0 && box.Right <= window.ActualWidth && box.Bottom <= window.ActualHeight, "Trend tracker clipped");
    }

    private static async Task ValidateChainTrendReadouts()
    {
        var output = Path.GetFullPath("artifacts/validation/chain-trend/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware); var images = new List<string>();
        SingleCandidateInspectorWindow? window = null;
        try
        {
            for (var method = 0; method < 2; method++)
            {
                var path = Path.Combine(output, $"method-{method}.mtproj");
                await new ProjectStore().SaveFileAsync(path, StabilityReadoutFixture.Create(method)); Require(await vm.OpenProjectAsync(path), vm.ErrorMessage);
                await vm.ReviewSingleCandidatesAsync(); Require(!vm.HasError, vm.ErrorMessage);
                Require(await vm.SaveProjectAsync(path) && await vm.OpenProjectAsync(path), vm.ErrorMessage);
                vm.AdvancedCandidate = vm.AdvancedRows.GroupBy(r => r.ChainKey).OrderByDescending(g => g.Count()).First().Last();
                var result = vm.AdvancedModal; var selection = vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToArray();
                window = new(vm); PrepareOffscreen(window); window.Show();
                var tabs = (TabControl)window.FindName("InspectorTabs"); var trend = (OxyPlot.Wpf.PlotView)window.FindName("TrendPlot");
                foreach (var size in new[] { (1200, 820), (760, 600) })
                {
                    window.Width = size.Item1; window.Height = size.Item2; tabs.SelectedIndex = 1; await Idle();
                    foreach (var key in new[] { "frequency", "damping" })
                    foreach (var focus in new[] { false, true })
                    {
                        await ShowChainTrendTracker(window, trend, key, focus);
                        await Save($"trend-{method}-{size.Item1}-{key}-{focus}"); ((IPlotView)trend).HideTracker();
                    }
                    foreach (var local in new[] { true, false })
                    {
                        tabs.SelectedIndex = local ? 0 : 1; await Idle();
                        var plot = local ? vm.SingleChainLocalPlot! : vm.SingleChainTrendPlot!; Require(plot is not null, "Missing candidate plot");
                        foreach (var axis in plot!.Axes) axis.Zoom(12.3, 12.4);
                        var reset = (Button)window.FindName(local ? "ResetLocalZoom" : "ResetTrendZoom");
                        typeof(MainWindowViewModel).GetProperty(nameof(vm.IsBusy))!.SetValue(vm, true); await Idle();
                        Require(reset.IsVisible && reset.IsEnabled, "Read-only reset unavailable while busy");
                        var rect = reset.TransformToAncestor(window).TransformBounds(new Rect(reset.RenderSize));
                        Require(rect.Right <= window.ActualWidth && rect.Bottom <= window.ActualHeight, "Reset button clipped");
                        reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle();
                        Require(plot.Axes.All(a => a.ActualMinimum != 12.3 || a.ActualMaximum != 12.4), "Reset did not restore axes");
                        typeof(MainWindowViewModel).GetProperty(nameof(vm.IsBusy))!.SetValue(vm, false);
                        if (local) await Save($"local-{method}-{size.Item1}");
                    }
                    var target = vm.SingleChainRows.First(); ((DataGrid)window.FindName("ChainGrid")).SelectedItem = target; await Idle();
                    Require(vm.SingleChainTrendPlot!.Series.OfType<ScatterSeries>().All(s => s.Points.Single().X == target.Pole.Order), "Focused order not linked");
                    Require(ReferenceEquals(result, vm.AdvancedModal) && selection.SequenceEqual(vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key)) && !vm.IsDirty, "Viewing changed selected/committed results");
                }
                window.Close(); window = null;
            }
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            File.WriteAllText(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", HardwareCalls = hardware.Calls,
                BindingErrors = errors.Messages, Screenshots = images, Methods = new[] { "LSCF", "VF" }, ActualCandidatesOnly = true, IndependentReadOnlyReset = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Chain trend UI passed: " + output);
        }
        finally { window?.Close(); vm.DisposeSignals(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window!.UpdateLayout(); }
        async Task Save(string name) { var file = Path.Combine(output, name + ".png"); await RenderVersionWindow(window!, file, (int)window!.Width, (int)window.Height); images.Add(file); }
    }
}
