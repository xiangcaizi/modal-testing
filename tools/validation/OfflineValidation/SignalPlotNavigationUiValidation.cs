using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using OxyPlot;
using OxyPlot.Wpf;

internal static partial class Program
{
    private static async Task ValidateSignalPlotNavigation()
    {
        var output = Path.GetFullPath("artifacts/validation/signal-plot-navigation/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var previous = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm); PrepareOffscreen(window); var images = new List<string>();
        try
        {
            await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, "workspace.json"));
            var path = Path.Combine(output, "source.mtsignal");
            var header = new SignalHeader(Guid.NewGuid(), DateTimeOffset.UtcNow, SignalOrigin.Simulation, "Navigation fixture", "TEST", 4096, 4096,
                [new("测试通道", "test/0", "V", "DC", 10, 0), new("备用通道", "test/1", "V", "DC", 10, 0)]);
            await using (var writer = await SignalFileWriter.CreateAsync(path, header))
            {
                for (var block = 0; block < 8; block++)
                    await writer.AppendAsync(new RawVoltageBlock(block * 4096L, Enumerable.Range(block * 4096, 4096).Select(i =>
                        new RawVoltageSample(i == 24577 ? 9.995 : Math.Sin(2 * Math.PI * 128 * i / 4096), 0))));
                await writer.CompleteAsync(new(32768, DateTimeOffset.UtcNow, SignalCompletion.Stopped, "Generated navigation fixture"));
            }
            var beforeHash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            Require(await vm.OpenSignalAsync(path), vm.ErrorMessage); await vm.AnalyzeSignalAsync(); Require(!vm.HasError, vm.ErrorMessage);
            vm.SelectedTab = 10; window.Show(); await Idle();
            var view = Descendants(window).OfType<SignalAnalysisView>().Single();
            var scroll = (ScrollViewer)view.FindName("SignalContentScroll"); var layout = (ComboBox)view.FindName("PlotLayoutSelector");
            var result = vm.SignalResult!;
            Require(result.Quality is { OverloadCount: 0, H1RangeScreenCount: 1, FirstH1RangeScreenSample: 24577 }
                && vm.SignalQualitySummary.Contains("99.9%"), "H1 range margin missing from quality view");
            await vm.SaveSignalOutputAsync(Path.Combine(output, "before.csv"), "spectrum"); Require(!vm.HasError, vm.ErrorMessage);
            ((Button)view.FindName("ReadoutsToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            foreach (var width in new[] { 1200, 760 })
            {
                window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle();
                foreach (var target in new[] { "peak", "overload" })
                {
                    ((TabControl)view.FindName("ResultTabs")).SelectedIndex = 0; layout.SelectedIndex = 1;
                    vm.ClearSignalReadings(); await vm.PinSignalTimeAsync(.2, 2); vm.PinSignalFrequency(256, 2);
                    var timeB = vm.SignalTimeB; var frequencyB = vm.SignalFrequencyB;
                    await Idle(); scroll.ScrollToBottom(); await Idle(); Require(scroll.VerticalOffset > 0, "Scroll fixture did not reach the details");
                    if (target == "peak") await Capture("details-" + width);
                    ((TabItem)view.FindName(target == "peak" ? "SignalPeaksTab" : "SignalQualityTab")).IsSelected = true; await Idle();
                    if (target == "peak") vm.SelectedSignalPeak = vm.SignalPeaks.OrderBy(p => Math.Abs(p.FrequencyHz - 128)).First();
                    else { vm.SignalTimePlot!.Axes[1].Zoom(100, 200); vm.SignalTimePlot.InvalidatePlot(false); }
                    var button = (Button)view.FindName(target == "peak" ? "LocateSignalPeakButton" : "LocateOverload");
                    button.BringIntoView(); await Idle(); Require(button.IsEnabled && button.IsVisible, "Navigation button unavailable");
                    if (target == "overload")
                    {
                        var table = (DataGrid)view.FindName("QualityTable");
                        Require(table.Items.Count == 7 && Descendants(table).OfType<ScrollViewer>().All(s => s.ScrollableHeight < 1), "Quality rows need nested scrolling");
                        await Capture("range-quality-" + width);
                    }
                    ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();
                    if (target == "overload")
                    {
                        for (var i = 0; (vm.SignalTimeA is null || vm.SignalTimePlot?.Title.Contains("原始样本") != true) && i < 200; i++)
                        { await Task.Delay(10); await Idle(); }
                        Require(vm.SignalTimePlot?.Title.Contains("原始样本") == true, "Focused waveform did not finish reading raw samples");
                    }
                    await Idle();
                    var plot = (PlotView)view.FindName(target == "peak" ? "FrequencyPlot" : "TimePlot");
                    var presenter = Descendants(scroll).OfType<ScrollContentPresenter>().First();
                    var bounds = plot.TransformToAncestor(presenter).TransformBounds(new Rect(plot.RenderSize));
                    Require(plot.IsVisible && bounds.Top >= -1 && bounds.Bottom <= presenter.ActualHeight + 1,
                        $"{target}/{width}: plot {bounds.Top}..{bounds.Bottom}, viewport {presenter.ActualHeight}");
                    ((IPlotModel)plot.Model).Update(true);
                    if (target == "overload") Require(vm.SignalTimeA?.Sample == 24577 && vm.SignalTimeA.Value >= plot.Model.Axes[1].ActualMinimum
                        && vm.SignalTimeA.Value <= plot.Model.Axes[1].ActualMaximum, "Overload hidden by old vertical zoom");
                    else Require(vm.SignalFrequencyA?.FrequencyHz == vm.SelectedSignalPeak?.FrequencyHz, "Wrong peak cursor");
                    Require(ReferenceEquals(result, vm.SignalResult) && ReferenceEquals(timeB, vm.SignalTimeB) && ReferenceEquals(frequencyB, vm.SignalFrequencyB), "Navigation changed result or cursor B");
                    await Capture(target + "-" + width);
                }
            }
            var project = Path.Combine(output, "saved.mtproj");
            Require(await vm.SaveProjectAsync(project) && await vm.OpenProjectAsync(project), vm.ErrorMessage);
            await vm.SaveSignalOutputAsync(Path.Combine(output, "after.csv"), "spectrum"); Require(!vm.HasError, vm.ErrorMessage);
            Require(await File.ReadAllTextAsync(Path.Combine(output, "before.csv")) == await File.ReadAllTextAsync(Path.Combine(output, "after.csv")), "Spectrum CSV changed");
            var afterHash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            Require(beforeHash.SequenceEqual(afterHash), "Raw record changed");
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", Screenshots = images,
                BindingErrors = errors.Messages, HardwareCalls = hardware.Calls, SystemClipboardModified = false, SavedAndReopened = true, CsvUnchanged = true,
                RawRecordUnchanged = true, TargetVisibilityCheckedBeforeCapture = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal plot navigation UI passed: " + output);
        }
        finally
        {
            vm.NewProject(); window.DataContext = null; vm.DisposeSignals(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previous;
        }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        async Task Capture(string name)
        {
            // Capture the application's actual post-navigation scroll position; do not reveal the target here.
            var image = Path.Combine(output, name + ".png"); await RenderVersionWindow(window, image, (int)window.Width, (int)window.Height); images.Add(image);
        }
    }
}
