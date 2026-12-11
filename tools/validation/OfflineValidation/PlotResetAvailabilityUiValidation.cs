using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;

internal static partial class Program
{
    private static async Task ValidatePlotResetAvailability()
    {
        var output = Path.GetFullPath("artifacts/validation/plot-reset-availability/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var images = new List<string>(); var hardware = new UnifiedNoHardware();
        try
        {
            foreach (var kind in new[] { "signal", "raw-signal", "imported", "legacy" })
            {
                var vm = new MainWindowViewModel(hardware); var window = new MainWindow(vm); PrepareOffscreen(window);
                try
                {
                    await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, kind + "-workspace.json"));
                    if (kind is "signal" or "raw-signal")
                    {
                        Require(await vm.OpenSignalAsync(await ManualSignal(Path.Combine(output, kind + ".mtsignal"), false)), vm.ErrorMessage);
                        if (kind == "signal") await vm.AnalyzeSignalAsync();
                        vm.SelectedTab = 10;
                    }
                    else if (kind == "imported")
                    {
                        var project = Path.Combine(output, "input.mtproj"); await new ProjectStore().SaveFileAsync(project, ModalPlotFixture.Create(0));
                        Require(await vm.OpenProjectAsync(project), vm.ErrorMessage); vm.SelectedFrequencySourceKind = FrequencySourceKind.ImportedFrf; vm.SelectedTab = 4;
                    }
                    else
                    {
                        await vm.CaptureFixtureAsync(false); vm.AcceptImpactCommand.Execute(null); await vm.ComputeSpectraAsync();
                        Require(vm.Spectra is not null, vm.ErrorMessage); vm.SelectedFrequencySourceKind = FrequencySourceKind.LegacyImpacts; vm.SelectedTab = 4;
                    }
                    window.Show(); await Idle();
                    var command = kind == "imported" ? vm.ResetZoomCommand : kind == "legacy" ? vm.ResetSpectralZoomCommand : vm.ResetSignalZoomCommand;
                    var reset = Descendants(window).OfType<Button>().Single(b => ReferenceEquals(b.Command, command));
                    if (kind is "signal" or "raw-signal")
                        ((ComboBox)Descendants(window).OfType<SignalAnalysisView>().Single().FindName("PlotLayoutSelector")).SelectedIndex = kind == "signal" ? 3 : 2;
                    command.Execute(null); await Idle();
                    var plots = kind == "imported" ? new[] { vm.Plot! } : kind == "legacy" ? new[] { vm.H1Plot!, vm.CoherencePlot! }
                        : new[] { vm.SignalTimePlot, vm.SignalSpectrumPlot }.OfType<PlotModel>().ToArray();
                    var ranges = plots.Select(Range).ToArray(); var input = (vm.SignalStartSeconds, vm.SignalEndSeconds, vm.StartFrequency, vm.EndFrequency);
                    var result = (vm.SignalResult, vm.Data, vm.Spectra);
                    var cancelPath = Path.Combine(output, kind + "-cancel.frf"); await File.WriteAllTextAsync(cancelPath, "100 1 2\n200 3 4");
                    var checkedBusy = false;
                    await vm.ImportAsync(cancelPath, _ =>
                    {
                        var frame = new DispatcherFrame(); Exception? failure = null;
                        window.Dispatcher.BeginInvoke(new Action(async () =>
                        {
                            try
                            {
                                Require(vm.IsBusy && !vm.CanImport && !vm.AnalyzeSignalCommand.CanExecute(null) && !vm.ApplyRangeCommand.CanExecute(null), "Input mutation was unlocked");
                                foreach (var width in new[] { 1200, 760 })
                                {
                                    window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle();
                                    foreach (var (plot, i) in plots.Select((p, i) => (p, i)))
                                    {
                                        var (low, high, _, _) = ranges[i]; var span = high - low;
                                        plot.Axes[0].Zoom(low + span * .2, high - span * .2); plot.Axes[1].Zoom(-13, 47);
                                    }
                                    Require(reset.IsEnabled && command.CanExecute(null), "Reset unavailable during pending work");
                                    reset.BringIntoView(); await Idle();
                                    ((IInvokeProvider)new ButtonAutomationPeer(reset).GetPattern(PatternInterface.Invoke)!).Invoke(); await Idle();
                                    Require(ranges.SequenceEqual(plots.Select(Range)), "Reset failed to restore axes");
                                    var bounds = reset.TransformToAncestor(window).TransformBounds(new Rect(new Point(), reset.RenderSize));
                                    Require(bounds.Top >= 0 && bounds.Bottom <= window.ActualHeight, "Reset is outside the window");
                                    var image = Path.Combine(output, $"{kind}-busy-{width}.png"); await RenderVersionWindow(window, image, width, width == 760 ? 600 : 820); images.Add(image);
                                    if (kind == "legacy")
                                    {
                                        var page = Descendants(window).OfType<SpectraView>().Single(v => v.IsVisible);
                                        foreach (var name in new[] { "H1View", "CoherenceView" })
                                        {
                                            var chart = (FrameworkElement)page.FindName(name); chart.BringIntoView(); await Idle();
                                            Require(VisibleHeight(chart, window) >= 150, name + " has insufficient visible height");
                                            if (width == 760)
                                            {
                                                var chartImage = Path.Combine(output, $"legacy-{name}-busy-{width}.png");
                                                await RenderVersionWindow(window, chartImage, width, 600); images.Add(chartImage);
                                            }
                                        }
                                    }
                                }
                                Require(input == (vm.SignalStartSeconds, vm.SignalEndSeconds, vm.StartFrequency, vm.EndFrequency), "Reset modified analysis input");
                                Require(result == (vm.SignalResult, vm.Data, vm.Spectra), "Reset replaced results"); checkedBusy = true;
                            }
                            catch (Exception e) { failure = e; }
                            finally { frame.Continue = false; }
                        }));
                        Dispatcher.PushFrame(frame);
                        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
                        return null;
                    });
                    Require(checkedBusy && !vm.IsBusy, "Cancelled operation did not complete");
                    var saved = Path.Combine(output, kind + "-saved.mtproj");
                    Require(await vm.SaveProjectAsync(saved) && await vm.OpenProjectAsync(saved), vm.ErrorMessage);
                    vm.NewProject(); Require(!vm.ResetZoomCommand.CanExecute(null) && !vm.ResetSignalZoomCommand.CanExecute(null) && !vm.ResetSpectralZoomCommand.CanExecute(null), "Empty project reset enabled");
                    async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
                }
                finally { vm.NewProject(); window.DataContext = null; vm.DisposeSignals(); window.Close(); }
            }
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", HardwareCalls = hardware.Calls,
                BindingErrors = errors.Messages, Screenshots = images, SystemClipboardModified = false, SavedAndReopened = true, Source = "isolated generated data only" }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Plot reset availability UI passed: " + output);
        }
        finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
        static (double, double, double, double) Range(PlotModel plot)
        { ((IPlotModel)plot).Update(true); return (plot.Axes[0].ActualMinimum, plot.Axes[0].ActualMaximum, plot.Axes[1].ActualMinimum, plot.Axes[1].ActualMaximum); }
        static double VisibleHeight(FrameworkElement child, Window window)
        {
            var visible = child.TransformToAncestor(window).TransformBounds(new Rect(new Point(), child.RenderSize));
            visible.Intersect(new Rect(new Point(), window.RenderSize));
            for (var parent = VisualTreeHelper.GetParent(child); parent is not null; parent = VisualTreeHelper.GetParent(parent))
                if (parent is ScrollViewer scroll)
                    visible.Intersect(scroll.TransformToAncestor(window).TransformBounds(new Rect(new Point(), scroll.RenderSize)));
            return visible.Height;
        }
    }
}
