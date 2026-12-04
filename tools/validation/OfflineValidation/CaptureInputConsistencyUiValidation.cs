using System.Diagnostics;
using System.IO;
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
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateCaptureInputConsistency()
    {
        var output = Path.GetFullPath("artifacts/validation/capture-input-consistency/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var previous = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var provider = new IepeDiagnosticFixture(); var vm = new MainWindowViewModel(provider);
        var window = new MainWindow(vm); PrepareOffscreen(window); var images = new List<string>();
        try
        {
            await vm.RefreshVoltageDevicesAsync(); vm.ApplySignalSetup(IepeDiagnosticFixture.Setup(vm.SignalCaptureSetup));
            vm.SelectedTab = 9; window.Show(); await Idle();
            var view = Descendants(window).OfType<SignalCaptureView>().Single();
            var rate = (TextBox)view.FindName("CaptureRateInput"); var error = (TextBlock)view.FindName("CaptureRateError");
            var start = (Button)view.FindName("StartRecording"); var check = (Button)view.FindName("CheckIepe");
            rate.Text = "4096,0"; await Idle();
            Require(error.IsVisible && error.Text.Contains("逗号") && !start.IsEnabled && !check.IsEnabled, "Comma input did not update both actions and inline error");
            Require(provider.LastStream is null, "Editing called device"); await Capture("invalid-rate");
            rate.Text = "4096.5"; await Idle();
            Require(!error.IsVisible && start.IsEnabled && check.IsEnabled, "Correcting rate did not restore actions"); await Capture("valid-rate");
            vm.SignalCaptureMode = 1; vm.LiveImpactTarget = ""; await Idle();
            Require(vm.LiveImpactSetupError.Contains("敲击次数") && vm.LiveImpactCount.Contains("—") && vm.LiveImpactInstruction.Contains("先完成"), "Invalid impact input lacks clear feedback");
            Require(!start.IsEnabled && check.IsEnabled, "Impact draft wrongly blocks independent line check"); await Capture("line-check-independent");
            ((IInvokeProvider)new ButtonAutomationPeer(check).GetPattern(PatternInterface.Invoke)!).Invoke();
            await Idle(); var deadline = DateTime.UtcNow.AddSeconds(10); while (vm.IsBusy && DateTime.UtcNow < deadline) await Task.Delay(10); await Idle();
            Require(!vm.IsBusy && !vm.HasError && !vm.HasSignalRecording && provider.LastStream?.Info.Settings.RequestedRateHz == 4096.5 && provider.LastStream.DisposeCount == 1, "Fixture line check failed or changed rate");
            Require(!start.IsEnabled && check.IsEnabled, "Line check changed impact setup readiness"); await Capture("line-check-completed");
            Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", RealHardwareCalls = 0,
                BindingErrors = errors.Messages, Screenshots = images, SystemClipboardModified = false,
                Source = "Generated IEPE provider; actual WPF inputs, command invocation and main window" }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Capture input consistency UI passed: " + output);
            async Task Capture(string name)
            {
                foreach (var width in new[] { 1200, 760 })
                {
                    window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle();
                    if (!((FrameworkElement)view.FindName("SettingsPane")).IsVisible)
                    {
                        var toggle = (Button)view.FindName("ParametersToggle");
                        ((IInvokeProvider)new ButtonAutomationPeer(toggle).GetPattern(PatternInterface.Invoke)!).Invoke(); await Idle();
                    }
                    if (name is "invalid-rate" or "valid-rate") { rate.BringIntoView(); if (error.IsVisible) error.BringIntoView(); await Idle(); }
                    else { ((TextBox)view.FindName("LiveImpactTarget")).BringIntoView(); await Idle(); }
                    var path = Path.Combine(output, $"{name}-{width}.png"); await RenderVersionWindow(window, path, width, width == 760 ? 600 : 820); images.Add(path);
                    if (name == "invalid-rate") { var bounds = error.TransformToAncestor(window).TransformBounds(new Rect(error.RenderSize)); Require(error.IsVisible && bounds.Top > 0 && bounds.Bottom <= window.ActualHeight && bounds.Width > 100, "Inline error hidden or clipped"); }
                }
            }
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previous; }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    }
}
