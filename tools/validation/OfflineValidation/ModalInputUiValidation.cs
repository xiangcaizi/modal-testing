using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using ModalTesting.Core.Acquisition;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateModalInputUi()
    {
        var output = Path.GetFullPath("artifacts/validation/modal-input-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var level = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error; PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware); Window? window = null; var images = new List<string>();
        try
        {
            var raw = new SignalTransferFixture.Reader(); var path = Path.Combine(output, "source.mtsignal");
            await using (var writer = await SignalFileWriter.CreateAsync(path, raw.Header))
            {
                await writer.AppendAsync(new RawVoltageBlock(0, 3, Enumerable.Range(0, (int)raw.SampleCount).SelectMany(i => raw.Values.Select(c => c[i]))));
                await writer.CompleteAsync(raw.Footer);
            }
            await vm.OpenSignalAsync(path); vm.SignalStartSeconds = "0"; vm.SignalEndSeconds = "3"; vm.SignalSegmentLength = "512"; vm.SignalOverlap = 0;
            vm.SignalWindow = vm.SignalWindows.Single(w => w.Kind == ModalTesting.Core.Signals.SignalWindow.Rectangular);
            var editor = vm.CreateSignalTransferEditor(); editor.Responses[1].Included = false; await vm.ComputeSignalTransferAsync(editor);
            editor.MinimumHz = "90"; editor.MaximumHz = "180"; Require(vm.AddSignalTransferMeasurements(editor), editor.Message);
            vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced);
            vm.AnalysisMinimum = "118"; vm.AnalysisMaximum = "180"; vm.AdvancedLowOrder = "2"; vm.AdvancedHighOrder = "6";
            await vm.RunAnalysisAsync(); Require(!vm.HasError, vm.ErrorMessage);
            vm.AdvancedCandidate = vm.AdvancedRows.OrderBy(r => Math.Abs(r.Pole.FrequencyHz - 120)).First();
            var baseline = vm.AdvancedModal;
            window = new ModalInputDiagnosisWindow(vm); PrepareOffscreen(window); window.Show();
            var scroll = (ScrollViewer)window.FindName("DiagnosisScroll");
            foreach (var (width, height, name) in new[] { (1200, 820, "wide"), (900, 700, "compact"), (700, 600, "small") })
            {
                scroll.ScrollToTop(); await Render("coverage-" + name, width, height);
                scroll.ScrollToBottom(); await Render("resolution-" + name, width, height);
            }
            Require(((Button)window.FindName("ApplyInputBand")).IsEnabled, "Band action disabled");
            Require(((Button)window.FindName("PrepareFinerInput")).IsEnabled, "Resolution action disabled");
            vm.AdvancedHighOrder = "8"; await System.Windows.Threading.Dispatcher.Yield();
            Require(!((Button)window.FindName("ApplyInputBand")).IsEnabled, "Pending parameters left actions enabled"); vm.AdvancedHighOrder = "6";
            Require(ReferenceEquals(baseline, vm.AdvancedModal), "Inspection changed scan");
            window.Close(); window = null;
            Require(vm.ApplyModalInputBand(), vm.ErrorMessage); await vm.RunAnalysisAsync(); Require(!vm.HasError, vm.ErrorMessage);
            vm.AnalysisVersionName = "频段修正后"; Require(vm.SaveSingleAnalysisVersion(), vm.ErrorMessage);
            window = new AnalysisVersionsWindow(vm, true); PrepareOffscreen(window); window.Show();
            ((Expander)window.FindName("VersionInputExpander")).IsExpanded = true; await Render("comparison-small", 760, 600);
            window.Close(); window = null;
            var project = Path.Combine(output, "diagnosed.mtproj"); Require(await vm.SaveProjectAsync(project) && await vm.OpenProjectAsync(project), vm.ErrorMessage);
            Require(vm.AnalysisVersions.Count == 2, "Versions did not round trip");
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { HardwareCalls = hardware.Calls, BindingErrors = errors.Messages,
                PendingGuardVerified = true, BaselineRetained = true, VersionsReopened = true, Screenshots = images }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Modal input UI validation: " + output);
        }
        finally { window?.Close(); vm.DisposeSignals(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = level; }
        async Task Render(string name, int width, int height)
        { var path = Path.Combine(output, name + ".png"); await RenderVersionWindow(window!, path, width, height); images.Add(path); }
    }
}
