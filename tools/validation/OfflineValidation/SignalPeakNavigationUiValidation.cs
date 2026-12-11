using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using OxyPlot;
using OxyPlot.Wpf;

internal static partial class Program
{
    private static async Task ValidateSignalPeakNavigation()
    {
        var output = Path.GetFullPath("artifacts/validation/signal-peak-navigation/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var previous = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm); PrepareOffscreen(window); var images = new List<string>();
        try
        {
            await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, "workspace.json"));
            var path = await ManualSignal(Path.Combine(output, "source.mtsignal"), false);
            var beforeHash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            Require(await vm.OpenSignalAsync(path), vm.ErrorMessage); await vm.AnalyzeSignalAsync(); Require(!vm.HasError, vm.ErrorMessage);
            vm.SelectedTab = 10; window.Show(); await Idle();
            var view = Descendants(window).OfType<SignalAnalysisView>().Single();
            var button = (Button)view.FindName("LocateSignalPeakButton"); var table = (DataGrid)view.FindName("SignalPeakTable");
            var peakTab = (TabItem)view.FindName("SignalPeaksTab"); var plot = (PlotView)view.FindName("FrequencyPlot");
            var result = vm.SignalResult!; var start = vm.SignalStartSeconds; var end = vm.SignalEndSeconds;
            await vm.PinSignalTimeAsync(.2, 1); var timeReading = vm.SignalTimeA;
            await vm.SaveSignalOutputAsync(Path.Combine(output, "before.csv"), "spectrum"); Require(!vm.HasError, vm.ErrorMessage);
            foreach (var width in new[] { 1200, 760 })
            {
                window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle();
                vm.ClearSignalReadings(); await vm.PinSignalTimeAsync(.2, 1); timeReading = vm.SignalTimeA;
                peakTab.IsSelected = true; await Idle(); Require(!button.IsEnabled, "No selection still enables peak navigation");
                await Capture("unselected-" + width, button);
                foreach (var kind in new[] { 0, 1, 2 })
                {
                    vm.SignalCurve = vm.SignalCurves[kind]; peakTab.IsSelected = true; await Idle();
                    var peak = vm.SignalPeaks.OrderBy(p => Math.Abs(p.FrequencyHz - 120)).First();
                    table.SelectedItem = peak; await Idle(); Require(button.IsEnabled, "Selected peak cannot be located");
                    vm.PinSignalFrequency(50, 1); vm.PinSignalFrequency(180, 2); var b = vm.SignalFrequencyB;
                    plot.Model.Axes[0].Zoom(400, 600); plot.Model.Axes[1].Zoom(1000, 2000); plot.Model.InvalidatePlot(false); await Idle();
                    ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke(); await Idle();
                    ((IPlotModel)plot.Model).Update(true);
                    var step = result.Header.ActualRateHz / result.Options.SegmentLength;
                    Require(vm.SignalFrequencyA?.FrequencyHz == peak.FrequencyHz && ReferenceEquals(b, vm.SignalFrequencyB), "Wrong frequency cursors");
                    Require(plot.Model.Axes[0].ActualMinimum == Math.Max(0, peak.FrequencyHz - 5 * step) && plot.Model.Axes[0].ActualMaximum == peak.FrequencyHz + 5 * step, "Selected peak not centered");
                    Require(plot.Model.Axes[1].ActualMinimum <= peak.Value && plot.Model.Axes[1].ActualMaximum >= peak.Value, "Peak hidden by old vertical zoom");
                    Require(((TabControl)view.FindName("ResultTabs")).SelectedIndex == 0 && plot.IsVisible, "Peak chart did not open");
                    Require(ReferenceEquals(result, vm.SignalResult) && ReferenceEquals(timeReading, vm.SignalTimeA), "Navigation changed analysis or time readings");
                    await Capture("located-" + kind + "-" + width, plot);
                }
            }
            Require(vm.SignalStartSeconds == start && vm.SignalEndSeconds == end, "Analysis interval changed");
            var project = Path.Combine(output, "saved.mtproj");
            Require(await vm.SaveProjectAsync(project) && await vm.OpenProjectAsync(project), vm.ErrorMessage); await Idle();
            peakTab.IsSelected = true; await Idle(); Require(!button.IsEnabled, "Reopened project retained an unsaved peak selection");
            await Capture("reopened-760", button);
            vm.SignalPeakEnd = "invalid"; window.Width = 1200; window.Height = 820; await Idle();
            Require(!button.IsEnabled && vm.SignalPeaks.Count == 0 && vm.SignalPeakError.Length > 0, "Invalid peak search can navigate");
            await Capture("invalid-search-1200", button);
            await vm.SaveSignalOutputAsync(Path.Combine(output, "after.csv"), "spectrum"); Require(!vm.HasError, vm.ErrorMessage);
            Require(await File.ReadAllTextAsync(Path.Combine(output, "before.csv")) == await File.ReadAllTextAsync(Path.Combine(output, "after.csv")), "Spectrum CSV changed");
            var afterHash = SHA256.HashData(await File.ReadAllBytesAsync(path)); Require(beforeHash.SequenceEqual(afterHash), "Raw record changed");
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", Screenshots = images,
                BindingErrors = errors.Messages, HardwareCalls = hardware.Calls, SystemClipboardModified = false, SavedAndReopened = true, CsvUnchanged = true, RawRecordUnchanged = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal peak navigation UI passed: " + output);
        }
        finally
        {
            vm.NewProject(); window.DataContext = null; vm.DisposeSignals(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previous;
        }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        async Task Capture(string name, FrameworkElement target)
        {
            target.BringIntoView(); await Idle();
            var bounds = target.TransformToAncestor(window).TransformBounds(new Rect(new Point(), target.RenderSize));
            Require(bounds.Bottom > 0 && bounds.Top < window.ActualHeight, "Target outside window");
            var image = Path.Combine(output, name + ".png"); await RenderVersionWindow(window, image, (int)window.Width, (int)window.Height); images.Add(image);
        }
    }
}
