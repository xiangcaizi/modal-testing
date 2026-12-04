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

internal static partial class Program
{
    private static async Task ValidateSignalTransferInteractions()
    {
        var output = Path.GetFullPath("artifacts/validation/transfer-interaction/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm); PrepareOffscreen(window); var images = new List<string>();
        try
        {
            await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, "workspace.json"));
            var recording = await ManualSignal(Path.Combine(output, "generated-impacts.mtsignal"), true);
            var hash = SHA256.HashData(File.ReadAllBytes(recording));
            Require(await vm.OpenSignalAsync(recording), vm.ErrorMessage); vm.SignalStartSeconds = "0"; vm.SignalEndSeconds = "22"; vm.SignalSegmentLength = "8192";
            Require(vm.OpenFrequencyForCurrentRecord(), vm.ErrorMessage); var editor = vm.FrequencyTransferEditor!;
            editor.AnalysisMode = 1; editor.ImpactThreshold = "5"; editor.ImpactPreTrigger = "128"; editor.TabIndex = 1;
            window.Show(); await Idle();
            var view = Descendants(window).OfType<FrequencyWorkspaceView>().Single().FindName("TransferWorkspace") as SignalTransferView ?? throw new InvalidOperationException("Missing H1 workspace");
            var detect = (Button)view.FindName("DetectImpacts"); var compute = (Button)view.FindName("ComputeTransfer");
            Click(detect); await Finished(); Require(editor.ImpactRows.Count == 3 && editor.ImpactTabIndex == 1, editor.Message);
            var preview = Descendants(view).OfType<Button>().Single(b => Equals(b.Content, "查看所选波形"));
            editor.AcceptCleanImpacts(); await Idle();
            var choices = (ComboBox)view.FindName("ImpactList");
            Require(choices.SelectedIndex == editor.ImpactIndex && choices.Text.Contains("已接受"), "Accepted candidate disappeared from selector");
            await Capture("review-accepted");
            Click(compute); await Finished(); Require(editor.HasResults && editor.TabIndex == 2, editor.Message);
            editor.TabIndex = 1; editor.ImpactTabIndex = 1; await Idle(); Click(preview); await Finished();
            var results = editor.Results; var plot = editor.ImpactPlot; var review = editor.ImpactReview!;
            editor.ImpactTabIndex = 0; await Idle(); Click(detect); vm.StopSignalOperation(); await Finished(); CheckNotice(0, "已取消"); await Capture("detection-cancelled");
            editor.ImpactTabIndex = 1; await Idle(); Click(preview); vm.StopSignalOperation(); await Finished(); CheckNotice(1, "已取消"); await Capture("preview-cancelled");
            // Inject a generated review mismatch to exercise an actual failed read, without changing recording bytes.
            editor.RestoreImpacts(new(review.Settings, review.Responses, review.Candidates.Select(c => c with { SampleFingerprint = new string('0', 64) }).ToArray()));
            Click(preview); await Finished(); CheckNotice(1, "波形读取失败"); await Capture("preview-failed");
            editor.RestoreImpacts(review); Click(preview); await Finished();
            Require(editor.ImpactTabIndex == 2 && !editor.HasOperationNotice && editor.ImpactPlot is not null, "Retry did not navigate and clear notice");
            await Capture("preview-retried");
            editor.ImpactTabIndex = 1; await Idle(); var fingerprints = results.Select(r => r.Fingerprint).ToArray();
            var project = Path.Combine(output, "saved.mtproj"); Require(await vm.SaveProjectAsync(project) && await vm.OpenProjectAsync(project), vm.ErrorMessage);
            var restored = vm.FrequencyTransferEditor!;
            Require(restored.TabIndex == 1 && restored.ImpactTabIndex == 1 && fingerprints.SequenceEqual(restored.Results.Select(r => r.Fingerprint)), "Save/reopen changed page or H1 results");
            await Idle(); Require(choices.SelectedIndex == restored.ImpactIndex && choices.SelectedItem is ImpactReviewRow, "Restored candidate disappeared from selector");
            Require(hash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(recording))), "Recording changed");
            Require(hardware.Calls == 0, "Hardware used"); Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", HardwareCalls = hardware.Calls,
                BindingErrors = errors.Messages, Screenshots = images, SystemClipboardModified = false, Source = "generated impacts and explicit review fingerprint fault injection only" }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal transfer interaction UI passed: " + output);

            void CheckNotice(int expectedTab, string text)
            {
                Require(editor.TabIndex == 1 && editor.ImpactTabIndex == expectedTab, "Cancelled or failed action navigated to old results");
                Require(editor.HasOperationNotice && ((TextBlock)view.FindName("TransferMessage")).IsVisible && editor.Message.Contains(text), "Operation notice is hidden");
                Require(ReferenceEquals(results, editor.Results) && ReferenceEquals(plot, editor.ImpactPlot), "Cancelled/failed action replaced prior results");
            }
            void Click(Button button) { Require(button.IsEnabled && button.IsVisible, "Action unavailable: " + button.Content); button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        async Task Finished()
        {
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (vm.IsBusy && DateTime.UtcNow < deadline) await Task.Delay(5);
            Require(!vm.IsBusy, "Operation did not finish"); await Idle();
        }
        async Task Capture(string name)
        {
            foreach (var width in new[] { 1200, 760 })
            { var path = Path.Combine(output, $"{name}-{width}.png"); await RenderVersionWindow(window, path, width, width == 760 ? 600 : 820); images.Add(path); }
        }
    }
}
