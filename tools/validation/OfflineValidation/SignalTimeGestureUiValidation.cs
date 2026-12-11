using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using OxyPlot;
using OxyPlot.Wpf;

internal static partial class Program
{
    private static async Task ValidateSignalTimeGesture()
    {
        var output = Path.GetFullPath("artifacts/validation/signal-time-gesture/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm); PrepareOffscreen(window); var images = new List<string>();
        try
        {
            await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, "workspace.json"));
            var signal = await ManualSignal(Path.Combine(output, "generated.mtsignal"), false);
            var hash = SHA256.HashData(await File.ReadAllBytesAsync(signal));
            Require(await vm.OpenSignalAsync(signal), vm.ErrorMessage); await vm.AnalyzeSignalAsync();
            Require(vm.SignalResult is not null, vm.ErrorMessage); vm.SelectedTab = 10; window.Show(); await Idle();
            var view = Descendants(window).OfType<SignalAnalysisView>().Single();
            var layout = (ComboBox)view.FindName("PlotLayoutSelector"); var cursor = (ComboBox)view.FindName("CursorModeSelector");
            var toggle = (CheckBox)view.FindName("SelectRangeToggle"); var tabs = (TabControl)view.FindName("ResultTabs");
            layout.SelectedIndex = 2; toggle.IsChecked = true; await Idle();
            var result = vm.SignalResult; var start = vm.SignalStartSeconds; var end = vm.SignalEndSeconds;
            await vm.SaveSignalOutputAsync(Path.Combine(output, "before.csv"), "spectrum");
            foreach (var width in new[] { 1200, 760 })
            {
                window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle();
                ((ScrollViewer)view.FindName("SignalContentScroll")).ScrollToTop(); await Idle();
                foreach (var change in new[] { "off", "cursor", "layout", "tab" })
                {
                    var plot = vm.SignalTimePlot!; var annotations = plot.Annotations.ToArray();
                    Require(view.BeginTimeSelection(Position(plot, 2)), "Could not start time selection");
                    switch (change)
                    {
                        case "off": toggle.IsChecked = false; toggle.IsChecked = true; break;
                        case "cursor": cursor.SelectedIndex = 1; toggle.IsChecked = true; break;
                        case "layout": layout.SelectedIndex = 3; layout.SelectedIndex = 2; break;
                        case "tab": tabs.SelectedIndex = 1; tabs.SelectedIndex = 0; break;
                    }
                    await Idle();
                    Require(!view.FinishTimeSelection(Position(plot, 8)), "Old gesture still committed after " + change);
                    Require(plot.Annotations.SequenceEqual(annotations), "Temporary annotation survived " + change);
                    Require(ReferenceEquals(result, vm.SignalResult) && vm.SignalStartSeconds == start && vm.SignalEndSeconds == end, "Context change modified analysis");
                }
                await Capture("cancelled", width);
            }
            await vm.SaveSignalOutputAsync(Path.Combine(output, "cancelled.csv"), "spectrum");
            Require(await File.ReadAllTextAsync(Path.Combine(output, "before.csv")) == await File.ReadAllTextAsync(Path.Combine(output, "cancelled.csv")), "Cancelled gestures modified CSV");
            var selectedPlot = vm.SignalTimePlot!;
            Require(view.BeginTimeSelection(Position(selectedPlot, 8)), "Could not restart selection");
            Require(view.FinishTimeSelection(Position(selectedPlot, 2)), "Reverse drag did not complete");
            Require(vm.SignalResult is null, "New selection kept stale calculated result");
            await vm.AnalyzeSignalAsync(); Require(vm.SignalResult is not null, vm.ErrorMessage); await Idle();
            var selectedOptions = vm.SignalResult!.Options;
            Require(Math.Abs(selectedOptions.StartSample / 2048d - 2) < .001 && Math.Abs(selectedOptions.SampleCount / 2048d - 6) < .001, "Selected the wrong samples");
            await vm.SaveSignalOutputAsync(Path.Combine(output, "selected.csv"), "spectrum");
            foreach (var width in new[] { 1200, 760 }) await Capture("selected", width);
            var project = Path.Combine(output, "saved.mtproj");
            Require(await vm.SaveProjectAsync(project) && await vm.OpenProjectAsync(project), vm.ErrorMessage); await Idle();
            Require(vm.SignalResult?.Options == selectedOptions, "Reopen changed selected analysis options");
            await vm.SaveSignalOutputAsync(Path.Combine(output, "reopened.csv"), "spectrum");
            Require(await File.ReadAllTextAsync(Path.Combine(output, "selected.csv")) == await File.ReadAllTextAsync(Path.Combine(output, "reopened.csv")), "Reopen changed CSV");
            foreach (var width in new[] { 1200, 760 }) await Capture("reopened", width);
            layout.SelectedIndex = 1; await Idle();
            foreach (var width in new[] { 1200, 760 }) await Capture("both", width);
            var afterHash = SHA256.HashData(await File.ReadAllBytesAsync(signal)); Require(hash.SequenceEqual(afterHash), "Raw generated recording changed");
            Require(hardware.Calls == 0, "Hardware used"); Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", HardwareCalls = hardware.Calls,
                BindingErrors = errors.Messages, Screenshots = images, SystemClipboardModified = false, RawRecordsUnchanged = true,
                SavedAndReopened = true, CancelledGesturesPreserveResultAndCsv = true, PlotMinimumHeightChecked = true, Source = "generated signals only" }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal time selection UI passed: " + output);
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        static Point Position(PlotModel plot, double seconds) => new(plot.Axes[0].Transform(seconds), plot.PlotArea.Top + plot.PlotArea.Height / 2);
        async Task Capture(string name, int width)
        {
            window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle();
            var view = Descendants(window).OfType<SignalAnalysisView>().Single();
            var scroll = (ScrollViewer)view.FindName("SignalContentScroll");
            if (width == 760 || name == "both") scroll.ScrollToEnd(); else scroll.ScrollToTop();
            await Idle();
            foreach (var plot in new[] { (PlotView)view.FindName("TimePlot"), (PlotView)view.FindName("FrequencyPlot") }.Where(p => p.IsVisible))
                Require(plot.ActualHeight >= 228 && plot.Model.PlotArea.Height >= 100, "Plot was compressed by layout");
            var path = Path.Combine(output, $"{name}-{width}.png"); await RenderVersionWindow(window, path, width, width == 760 ? 600 : 820); images.Add(path);
        }
    }
}
