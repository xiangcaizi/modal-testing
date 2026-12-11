using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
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
using OxyPlot.Annotations;
using OxyPlot.Wpf;

internal static partial class Program
{
    private static async Task ValidateTransferViewportGesture()
    {
        var output = Path.GetFullPath("artifacts/validation/transfer-gesture-viewport/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var previous = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm); PrepareOffscreen(window); var images = new List<string>(); var cancellations = 0;
        try
        {
            await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, "workspace.json"));
            var raw = new SignalTransferFixture.Reader(); var path = Path.Combine(output, "source.mtsignal");
            await using (var writer = await SignalFileWriter.CreateAsync(path, raw.Header))
            {
                await writer.AppendAsync(new RawVoltageBlock(0, 3, Enumerable.Range(0, (int)raw.SampleCount).SelectMany(i => raw.Values.Select(c => c[i]))));
                await writer.CompleteAsync(raw.Footer);
            }
            var beforeHash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            Require(await vm.OpenSignalAsync(path), vm.ErrorMessage);
            vm.SignalStartSeconds = "0"; vm.SignalEndSeconds = "3"; vm.SignalSegmentLength = "1024"; vm.SignalOverlap = 0;
            vm.SignalWindow = vm.SignalWindows.Single(w => w.Kind == ModalTesting.Core.Signals.SignalWindow.Rectangular);
            Require(vm.OpenFrequencyForCurrentRecord(), vm.ErrorMessage); var editor = vm.FrequencyTransferEditor!;
            Require(await vm.ComputeSignalTransferAsync(editor), editor.Message); editor.TabIndex = 2;
            editor.MinimumHz = "90"; editor.MaximumHz = "150"; var results = editor.Results;
            Require(vm.AddSignalTransferMeasurements(editor, continueToModalAnalysis: false), editor.Message);
            vm.SelectedExportSource = vm.ExportSources.Single(s => s.Kind == ExportSource.SignalH1);
            Require(await vm.ExportResultsAsync(Path.Combine(output, "before.csv")), vm.ErrorMessage);
            // Archiving intentionally opens the read-only source; explicitly return to its editable draft.
            vm.SelectedFrequencySourceKind = FrequencySourceKind.SignalRecord; editor = vm.FrequencyTransferEditor!;
            window.Show(); await Idle();
            var view = (SignalTransferView)Descendants(window).OfType<FrequencyWorkspaceView>().Single().FindName("TransferWorkspace");
            foreach (var width in new[] { 1200, 760 })
            {
                window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle();
                foreach (var (name, chart) in new[] { "TransferPlot", "CoherencePlot", "ForcePlot", "ResponsePlot" }.Select((name, chart) => (name, chart)))
                {
                    editor.ChartTabIndex = chart; editor.SelectBand = true; editor.FocusBand(); await Idle();
                    var plot = (PlotView)view.FindName(name); plot.BringIntoView(); await Idle();
                    foreach (var change in new[] { "zoom", "reset", "resize" })
                    {
                        editor.FocusBand(); await Idle();
                        Require(view.BeginBandSelection(plot, At(plot, 105)), "Cannot begin " + change);
                        if (change == "zoom") { plot.Model.Axes[0].Zoom(95, 140); plot.Model.InvalidatePlot(false); }
                        else if (change == "reset") editor.ResetFrequencyZoom();
                        else window.Width = width + 80;
                        await Idle();
                        Require(!view.FinishBandSelection(At(plot, 125)), "Stale gesture survived " + change);
                        Require(editor.MinimumHz == "90" && editor.MaximumHz == "150", "Cancelled gesture changed band");
                        Require(!plot.Model.Annotations.OfType<RectangleAnnotation>().Any(a => a.Tag is null), "Temporary annotation survived");
                        cancellations++; window.Width = width; await Idle();
                    }
                    editor.FocusBand(); await Idle();
                    Require(view.BeginBandSelection(plot, At(plot, 130.1)) && view.FinishBandSelection(At(plot, 100.1)), "Cannot restart reverse selection");
                    Require(editor.MinimumHz == "101" && editor.MaximumHz == "130", "New selection was not committed");
                    Require(ReferenceEquals(results, editor.Results), "Selection replaced computed H1");
                    await Capture(name + "-" + width, plot);
                    editor.MinimumHz = "90"; editor.MaximumHz = "150";
                }
            }
            editor.FocusBand();
            var project = Path.Combine(output, "saved.mtproj");
            Require(await vm.SaveProjectAsync(project) && await vm.OpenProjectAsync(project), vm.ErrorMessage); await Idle();
            editor = vm.FrequencyTransferEditor!;
            Require(editor.MinimumHz == "90" && editor.MaximumHz == "150", "Restored draft band differs");
            var restored = (PlotView)view.FindName("ResponsePlot"); await Capture("reopened-draft-760", restored);
            vm.SelectedFrequencySourceKind = FrequencySourceKind.SavedH1; editor = vm.FrequencyTransferEditor!;
            window.Width = 1200; window.Height = 820; editor.ChartTabIndex = 0; await Idle();
            var savedPlot = (PlotView)view.FindName("TransferPlot");
            Require(editor.IsSaved && !view.BeginBandSelection(savedPlot, At(savedPlot, 105)), "Read-only source accepts selection");
            await Capture("saved-source-1200", savedPlot);
            vm.SelectedExportSource = vm.ExportSources.Single(s => s.Kind == ExportSource.SignalH1);
            Require(await vm.ExportResultsAsync(Path.Combine(output, "after.csv")), vm.ErrorMessage);
            Require(await File.ReadAllTextAsync(Path.Combine(output, "before.csv")) == await File.ReadAllTextAsync(Path.Combine(output, "after.csv")), "Export changed");
            var afterHash = SHA256.HashData(await File.ReadAllBytesAsync(path)); Require(beforeHash.SequenceEqual(afterHash), "Raw record changed");
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", Screenshots = images, Cancellations = cancellations,
                BindingErrors = errors.Messages, HardwareCalls = hardware.Calls, SystemClipboardModified = false, SavedAndReopened = true, CsvUnchanged = true, RawRecordUnchanged = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Transfer viewport gesture UI passed: " + output);

            async Task Capture(string name, PlotView plot)
            {
                plot.BringIntoView(); await Idle();
                var scroll = (ScrollViewer)view.FindName("FrequencyContentScroll");
                var bounds = plot.TransformToAncestor(scroll).TransformBounds(new Rect(new Point(), plot.RenderSize));
                Require(Math.Min(bounds.Bottom, scroll.ViewportHeight) - Math.Max(bounds.Top, 0) >= 140, "Chart is not visible");
                var image = Path.Combine(output, name + ".png"); await RenderVersionWindow(window, image, (int)window.Width, (int)window.Height); images.Add(image);
            }
        }
        finally
        {
            vm.NewProject(); window.DataContext = null; vm.DisposeSignals(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previous;
        }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        static Point At(PlotView plot, double hz) => new(plot.Model.Axes[0].Transform(hz), plot.Model.PlotArea.Top + plot.Model.PlotArea.Height / 2);
    }
}
