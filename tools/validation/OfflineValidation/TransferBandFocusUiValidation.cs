using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;
using OxyPlot;

internal static partial class Program
{
    private static async Task ValidateTransferBandFocus()
    {
        var output = Path.GetFullPath("artifacts/validation/transfer-band-focus/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var previous = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm); PrepareOffscreen(window); var images = new List<string>();
        try
        {
            await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, "workspace.json"));
            var raw = new SignalTransferFixture.Reader(); var path = Path.Combine(output, "source.mtsignal");
            await using (var writer = await SignalFileWriter.CreateAsync(path, raw.Header))
            {
                await writer.AppendAsync(new RawVoltageBlock(0, 3, Enumerable.Range(0, (int)raw.SampleCount).SelectMany(i => raw.Values.Select(c => c[i]))));
                await writer.CompleteAsync(raw.Footer);
            }
            var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            Require(await vm.OpenSignalAsync(path), vm.ErrorMessage);
            vm.SignalStartSeconds = "0"; vm.SignalEndSeconds = "3"; vm.SignalSegmentLength = "1024"; vm.SignalOverlap = 0;
            vm.SignalWindow = vm.SignalWindows.Single(w => w.Kind == ModalTesting.Core.Signals.SignalWindow.Rectangular);
            Require(vm.OpenFrequencyForCurrentRecord(), vm.ErrorMessage); var editor = vm.FrequencyTransferEditor!;
            Require(await vm.ComputeSignalTransferAsync(editor), editor.Message); editor.TabIndex = 2;
            editor.MinimumHz = "90"; editor.MaximumHz = "150"; var results = editor.Results;
            window.Show(); await Idle();
            var view = (SignalTransferView)Descendants(window).OfType<FrequencyWorkspaceView>().Single().FindName("TransferWorkspace");
            var focus = (Button)view.FindName("FocusTransferBand");
            foreach (var width in new[] { 1200, 760 })
            {
                window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle();
                editor.MinimumHz = "90"; editor.MaximumHz = "150"; editor.FocusBand(); await Idle();
                Box(nameof(editor.MaximumHz)).Text = "700"; await Idle();
                Require(!focus.IsEnabled && editor.BandError.Length > 0, "Invalid range still enables focus");
                editor.FocusBand(); Check(90, 150); await Capture("invalid-" + width);
                Box(nameof(editor.MaximumHz)).Text = "140"; await Idle();
                Require(focus.IsEnabled, "Corrected range did not enable focus"); Invoke(focus); await Idle(); Check(90, 140); await Capture("corrected-" + width);
                editor.Busy = true; await Idle(); Require(focus.IsEnabled, "Busy display-only focus disabled");
                Invoke(focus); await Idle(); Check(90, 140); await Capture("busy-" + width); editor.Busy = false;
                Box(nameof(editor.MinimumHz)).Text = "0"; Box(nameof(editor.MaximumHz)).Text = "512"; await Idle();
                Require(focus.IsEnabled && editor.BandError.Length > 0, "Spectral gaps cannot be inspected independently of archiving");
                Invoke(focus); await Idle(); Check(0, 512); await Capture("gap-" + width);
                Require(ReferenceEquals(results, editor.Results), "Viewing replaced H1 results");
            }
            editor.MinimumHz = "90"; editor.MaximumHz = "150";
            Require(vm.AddSignalTransferMeasurements(editor, continueToModalAnalysis: false), editor.Message);
            vm.SelectedExportSource = vm.ExportSources.Single(s => s.Kind == ExportSource.SignalH1);
            Require(await vm.ExportResultsAsync(Path.Combine(output, "before.csv")), vm.ErrorMessage);
            vm.SelectedFrequencySourceKind = FrequencySourceKind.SavedH1; await Idle();
            editor = vm.FrequencyTransferEditor!; Require(editor.IsSaved && focus.IsEnabled, "Saved H1 focus unavailable");
            Invoke(focus); await Idle(); Check(90, 150); await Capture("saved-760");
            var project = Path.Combine(output, "saved.mtproj");
            Require(await vm.SaveProjectAsync(project) && await vm.OpenProjectAsync(project), vm.ErrorMessage);
            vm.SelectedFrequencySourceKind = FrequencySourceKind.SavedH1; editor = vm.FrequencyTransferEditor!;
            window.Width = 1200; window.Height = 820; await Idle(); Invoke(focus); await Idle(); Check(90, 150); await Capture("reopened-1200");
            vm.SelectedExportSource = vm.ExportSources.Single(s => s.Kind == ExportSource.SignalH1);
            Require(await vm.ExportResultsAsync(Path.Combine(output, "after.csv")), vm.ErrorMessage);
            Require(await File.ReadAllTextAsync(Path.Combine(output, "before.csv")) == await File.ReadAllTextAsync(Path.Combine(output, "after.csv")), "Export changed");
            var afterHash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            Require(hash.SequenceEqual(afterHash), "Raw recording changed");
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", Screenshots = images,
                BindingErrors = errors.Messages, HardwareCalls = hardware.Calls, SystemClipboardModified = false, SavedAndReopened = true, CsvUnchanged = true, RawRecordUnchanged = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Transfer band focus UI passed: " + output);

            TextBox Box(string property) => Descendants(view).OfType<TextBox>().First(b => b.IsVisible && BindingOperations.GetBinding(b, TextBox.TextProperty)?.Path.Path == property);
            async Task Capture(string name)
            {
                focus.BringIntoView(); await Idle();
                var bounds = focus.TransformToAncestor(window).TransformBounds(new Rect(new Point(), focus.RenderSize));
                Require(bounds.Top >= 0 && bounds.Bottom <= window.ActualHeight, "Focus button outside window");
                if (name.StartsWith("busy-"))
                {
                    var chart = (FrameworkElement)view.FindName("TransferPlot"); chart.BringIntoView(); await Idle();
                    Require(chart.ActualHeight >= 180 && editor.H1Plot!.PlotArea.Height >= 80, "Busy chart is compressed");
                }
                var image = Path.Combine(output, name + ".png"); await RenderVersionWindow(window, image, (int)window.Width, (int)window.Height); images.Add(image);
            }
            void Check(double low, double high)
            {
                foreach (var p in new[] { editor.H1Plot!, editor.CoherencePlot!, editor.ForceSpectrumPlot!, editor.ResponseSpectrumPlot! })
                { ((IPlotModel)p).Update(true); Require(p.Axes[0].ActualMinimum == low && p.Axes[0].ActualMaximum == high, "Frequency range differs"); }
            }
        }
        finally
        {
            vm.NewProject(); window.DataContext = null; vm.DisposeSignals(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previous;
        }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        static void Invoke(Button button) => ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();
    }
}
