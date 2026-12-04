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
    private static async Task ValidateSignalInputConsistency()
    {
        var output = Path.GetFullPath("artifacts/validation/signal-input-consistency/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var previous = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm); PrepareOffscreen(window); var images = new List<string>();
        try
        {
            var signal = await ManualSignal(Path.Combine(output, "generated-signal.mtsignal"), false);
            var hash = SHA256.HashData(File.ReadAllBytes(signal));
            Require(await vm.OpenSignalAsync(signal), vm.ErrorMessage); vm.FullSignalRangeCommand.Execute(null); vm.SignalSegmentLength = "4096";
            await vm.AnalyzeSignalAsync(); var result = vm.SignalResult; Require(result is not null, vm.ErrorMessage);
            vm.SelectedTab = 10; window.Show(); await Idle();
            var analysis = Descendants(window).OfType<SignalAnalysisView>().Single();
            foreach (var expander in Descendants(analysis).OfType<Expander>().Where(e => Equals(e.Header, "传感器灵敏度换算"))) expander.IsExpanded = true;
            await Idle();
            var restore = Descendants(analysis).OfType<Button>().Single(b => Equals(b.Content, "恢复采集时设置"));
            Require(!restore.IsEnabled, "Unchanged calibration restore should be unavailable");
            var full = Descendants(analysis).OfType<Button>().Single(b => Equals(b.Content, "使用完整记录"));
            Invoke(full); await Idle(); Require(ReferenceEquals(result, vm.SignalResult), "Same full range cleared the spectrum");
            ((ComboBox)analysis.FindName("PlotLayoutSelector")).SelectedIndex = 3;
            await Capture("same-range-and-calibration", restore);
            // Keep settings visible when checking the compact layout too.
            if (!((Border)analysis.FindName("SettingsPane")).IsVisible) Invoke((Button)analysis.FindName("ParametersToggle"));
            await Idle();
            ((TextBox)analysis.FindName("SensitivityValue")).Text = "bad"; await Idle();
            Require(restore.IsEnabled && vm.SignalResult is null, "Invalid calibration cannot be restored"); await Capture("calibration-error", (TextBox)analysis.FindName("SensitivityValue"));
            Invoke(restore); await Idle(); Require(!restore.IsEnabled && !vm.SignalCalibration!.HasErrors, "Calibration recovery did not update the button");
            await vm.AnalyzeSignalAsync(); Require(vm.SignalResult is not null, vm.ErrorMessage);

            var impacts = await ManualSignal(Path.Combine(output, "generated-impacts.mtsignal"), true);
            Require(await vm.OpenSignalAsync(impacts), vm.ErrorMessage); vm.SignalStartSeconds = "0"; vm.SignalEndSeconds = "22"; vm.SignalSegmentLength = "8192";
            Require(vm.OpenFrequencyForCurrentRecord(), vm.ErrorMessage); var editor = vm.FrequencyTransferEditor!;
            editor.AnalysisMode = 1; editor.ImpactPreTrigger = "128"; editor.TabIndex = 1; await Idle();
            var view = (SignalTransferView)Descendants(window).OfType<FrequencyWorkspaceView>().Single().FindName("TransferWorkspace");
            Box("ImpactThreshold").Text = "0,5"; await Idle();
            Require(!((Button)view.FindName("DetectImpacts")).IsEnabled && editor.ImpactError.Contains("正向触发阈值"), "Invalid threshold was accepted"); await Capture("impact-number-error");
            var inputError = (TextBlock)view.FindName("ImpactInputErrorText");
            var errorPosition = inputError.TransformToAncestor(window).Transform(new Point(0, 0));
            var detect = (Button)view.FindName("DetectImpacts"); var detectPosition = detect.TransformToAncestor(window).Transform(new Point(0, 0));
            Require(errorPosition.Y >= 0 && errorPosition.Y + inputError.ActualHeight < window.ActualHeight - 60 &&
                detectPosition.Y + detect.ActualHeight < window.ActualHeight - 60, "Compact input feedback or detect button is offscreen");
            Box("ImpactThreshold").Text = "5"; await Idle(); Invoke((Button)view.FindName("DetectImpacts")); await Finished(); editor.AcceptCleanImpacts();
            Invoke((Button)view.FindName("ComputeTransfer")); await Finished(); Require(editor.HasResults, editor.Message);
            editor.MinimumHz = "20"; editor.MaximumHz = "220"; editor.TabIndex = 2; await Idle(); var results = editor.Results;
            Box("MinimumHz").Text = "2,0"; await Idle();
            Require(!editor.CanAdd && !vm.CanEnterModalFromFrequency && editor.BandError.Contains("频段下限"), "Invalid band still allows modal entry"); await Capture("band-number-error");
            Box("MinimumHz").Text = "2e1"; await Idle(); Require(editor.CanAdd && vm.CanEnterModalFromFrequency && ReferenceEquals(results, editor.Results), "Corrected band did not recover"); await Capture("band-corrected");
            Require(vm.AddSignalTransferMeasurements(editor), editor.Message);
            var project = Path.Combine(output, "saved.mtproj"); Require(await vm.SaveProjectAsync(project), vm.ErrorMessage); Require(await vm.OpenProjectAsync(project), vm.ErrorMessage);
            Require(vm.CurrentSignalTransfer is { MinimumHz: 20, MaximumHz: 220 }, "Reopen changed the selected band");
            Require(hash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(signal))), "Recording changed");
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", HardwareCalls = hardware.Calls,
                BindingErrors = errors.Messages, Screenshots = images, SystemClipboardModified = false, Source = "Generated signals; actual WPF fields and invoked buttons" }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal input consistency UI passed: " + output);
            TextBox Box(string property) => Descendants(view).OfType<TextBox>().Single(b => BindingOperations.GetBinding(b, TextBox.TextProperty)?.Path.Path == property);
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previous; }
        static void Invoke(Button button) { Require(button.IsEnabled && button.IsVisible, "Unavailable: " + button.Content); ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        async Task Finished() { await Idle(); var deadline = DateTime.UtcNow.AddSeconds(20); while (vm.IsBusy && DateTime.UtcNow < deadline) await Task.Delay(5); Require(!vm.IsBusy, "Operation timeout"); await Idle(); }
        async Task Capture(string name, FrameworkElement? focus = null)
        { foreach (var width in new[] { 1200, 760 }) {
            window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle();
            if (focus is not null) { focus.BringIntoView(); await Idle(); }
            var path = Path.Combine(output, $"{name}-{width}.png"); await RenderVersionWindow(window, path, width, width == 760 ? 600 : 820); images.Add(path);
        } }
    }
}
