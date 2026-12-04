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
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

internal static partial class Program
{
    private static async Task ValidateImpactWaveformContext()
    {
        var output = Path.GetFullPath("artifacts/validation/impact-waveform-context/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var previous = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm); PrepareOffscreen(window); var images = new List<string>();
        try
        {
            var record = await ManualSignal(Path.Combine(output, "generated-impacts.mtsignal"), true);
            var hash = SHA256.HashData(File.ReadAllBytes(record));
            Require(await vm.OpenSignalAsync(record), vm.ErrorMessage); vm.SignalStartSeconds = "0"; vm.SignalEndSeconds = "22"; vm.SignalSegmentLength = "8192";
            Require(vm.OpenFrequencyForCurrentRecord(), vm.ErrorMessage); var editor = vm.FrequencyTransferEditor!;
            editor.AnalysisMode = 1; editor.ImpactPreTrigger = "128"; editor.ImpactThreshold = "5"; editor.TabIndex = 1; editor.ImpactTabIndex = 2;
            window.Show(); await Idle();
            var view = (SignalTransferView)Descendants(window).OfType<FrequencyWorkspaceView>().Single().FindName("TransferWorkspace");
            Require(((Border)view.FindName("ImpactWaveformPlaceholder")).IsVisible, "Missing no-review placeholder"); await Capture("before-detection");
            editor.ImpactTabIndex = 0; await Idle(); Click((Button)view.FindName("DetectImpacts")); await Finished();
            editor.AcceptCleanImpacts(); Click((Button)view.FindName("ComputeTransfer")); await Finished(); Require(editor.HasResults, editor.Message);
            editor.TabIndex = 1; editor.ImpactTabIndex = 2; editor.ImpactIndex = 1; editor.ImpactResponseIndex = 2; await Idle();
            Click((Button)view.FindName("ReadImpactWaveform")); await Finished(); Require(editor.ImpactPlot is not null, editor.Message); await Capture("loaded-z");
            var results = editor.Results; var review = editor.ImpactReview;
            var response = Descendants(view).OfType<ComboBox>().Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "敲击波形响应通道");
            response.SelectedIndex = 0; await Idle(); Require(editor.ImpactPlot is null && ((Border)view.FindName("ImpactWaveformPlaceholder")).IsVisible, "Changed response shows stale waveform");
            Require(ReferenceEquals(results, editor.Results) && ReferenceEquals(review, editor.ImpactReview), "Viewing response changed H1 or review"); await Capture("changed-response");
            Click((Button)view.FindName("ReadImpactWaveform")); await Finished(); Require(!((Border)view.FindName("ImpactWaveformPlaceholder")).IsVisible, "Read did not dismiss prompt");
            editor.MinimumHz = "20"; editor.MaximumHz = "220"; editor.ResultIndex = 2;
            Require(vm.AddSignalTransferMeasurements(editor, false), editor.Message); var saved = vm.FrequencyTransferEditor!;
            Require(saved.IsSaved && saved.ImpactReview!.Responses[saved.ImpactResponseIndex] == 3, "Saved Z frequency response opened another waveform response");
            saved.TabIndex = 1; saved.ImpactTabIndex = 2; await Idle(); Click((Button)view.FindName("ReadImpactWaveform")); await Finished(); await Capture("saved-z-context");
            Require(vm.OpenFrequencyForCurrentRecord(), vm.ErrorMessage); editor = vm.FrequencyTransferEditor!;
            editor.TabIndex = 1; editor.ImpactTabIndex = 2; editor.ImpactResponseIndex = 2;
            var fingerprints = editor.Results.Select(r => r.Fingerprint).ToArray();
            var project = Path.Combine(output, "waveform-context.mtproj"); Require(await vm.SaveProjectAsync(project), vm.ErrorMessage); Require(await vm.OpenProjectAsync(project), vm.ErrorMessage);
            editor = vm.FrequencyTransferEditor!; await Idle(); Require(editor.ImpactTabIndex == 2 && editor.ImpactIndex == 1 && editor.ImpactResponseIndex == 2 && editor.ImpactPlot is null, "Reopen changed waveform page or selection");
            Require(fingerprints.SequenceEqual(editor.Results.Select(r => r.Fingerprint)), "Reopen changed H1"); await Capture("restored-waveform-page");
            Click((Button)view.FindName("ReadImpactWaveform")); await Finished(); Require(editor.ImpactPlot is not null, editor.Message);
            Require(hash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(record))), "Raw record changed");
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", HardwareCalls = hardware.Calls,
                BindingErrors = errors.Messages, Screenshots = images, SystemClipboardModified = false, Source = "Generated signals; actual WPF main window, response selector and invoked buttons" }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Impact waveform context UI passed: " + output);
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previous; }
        static void Click(Button button) { Require(button.IsEnabled && button.IsVisible, "Unavailable: " + button.Content); ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        async Task Finished() { await Idle(); var deadline = DateTime.UtcNow.AddSeconds(20); while (vm.IsBusy && DateTime.UtcNow < deadline) await Task.Delay(5); Require(!vm.IsBusy, "Operation timeout"); await Idle(); }
        async Task Capture(string name)
        { foreach (var width in new[] { 1200, 760 }) {
            window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle();
            var path = Path.Combine(output, $"{name}-{width}.png"); await RenderVersionWindow(window, path, width, width == 760 ? 600 : 820); images.Add(path);
        } }
    }
}
