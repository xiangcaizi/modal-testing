using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateDeviceSetupConsistency()
    {
        var output = Path.GetFullPath("artifacts/validation/device-setup-consistency/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var previous = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var provider = new DeviceCapabilityFixture(); var vm = new MainWindowViewModel(provider);
        var main = new MainWindow(vm); PrepareOffscreen(main); var screenshots = new List<string>();
        try
        {
            await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, "workspace.json")); await vm.RefreshVoltageDevicesAsync();
            var edit = vm.CreateSignalSetupEditor(); edit.SelectedChannel.ExcitationAmps = .002;
            var setup = edit.Snapshot(); vm.ApplySignalSetup(new(setup.Id, setup.Revision,
                setup.Channels.Select((c, i) => i == 1 ? c with { Input = new(InputCoupling.DC) } : c).ToArray()));
            vm.SelectedTab = 9; main.Show(); await Idle();
            var view = Descendants(main).OfType<SignalCaptureView>().Single();
            var start = (Button)view.FindName("StartRecording"); var error = (TextBlock)view.FindName("CaptureSetupError");
            var changed = DeviceCapabilityFixture.ModuleCapabilities with { IepeCurrentAmps = .0021, SupportedIepeCurrents = new[] { .0021 } };
            provider.Devices = [DeviceCapabilityFixture.Module(changed)]; await vm.RefreshVoltageDevicesAsync(); await Idle();
            Require(!start.IsEnabled && error.Text.Contains("IEPE 2 mA") && provider.OpenCalls == 0, "Current mismatch enabled capture or opened a device");
            await MainCapture("incompatible-current");
            edit = vm.CreateSignalSetupEditor(); edit.SelectedChannel.ExcitationAmps = .0021; vm.ApplySignalSetup(edit.Snapshot()); await Idle();
            Require(start.IsEnabled && error.Visibility == Visibility.Collapsed, "Corrected current did not restore capture");
            await MainCapture("current-corrected");
            provider.Devices = [DeviceCapabilityFixture.Module(changed, "cDAQ1Mod2")]; await vm.RefreshVoltageDevicesAsync(); await Idle();
            Require(!start.IsEnabled && error.Text.Contains("重新绑定"), "Changed device did not invalidate physical binding");
            await MainCapture("input-rebind-required");
            edit = vm.CreateSignalSetupEditor(); for (var i = 0; i < edit.Channels.Count; i++) edit.Channels[i].PhysicalChannel = edit.AvailableInputs[i];
            vm.ApplySignalSetup(edit.Snapshot());
            provider.Devices = [DeviceCapabilityFixture.Module(changed with { SupportedCouplings = new[] { InputCoupling.AC } }, "cDAQ1Mod2")];
            await vm.RefreshVoltageDevicesAsync(); await Idle(); Require(!start.IsEnabled && error.Text.Contains("DC"), "Fixed-AC mismatch was ignored");
            edit = vm.CreateSignalSetupEditor(); edit.SelectedChannel = edit.Channels[1];
            var dialog = new SignalSetupWindow(edit); PrepareOffscreen(dialog);
            try
            {
                dialog.Show(); await Idle(); var coupling = (ComboBox)dialog.FindName("InputCouplingSelector");
                Require(coupling.SelectedItem is InputCoupling.DC && Validation.GetHasError(coupling), "Saved unsupported coupling was blank or unmarked");
                Require(!Validation.GetHasError((ComboBox)dialog.FindName("ChannelSelector")) && !Validation.GetHasError((DataGrid)dialog.FindName("ChannelGrid")), "Channel selection incorrectly marked invalid");
                Require(!Descendants((DataGrid)dialog.FindName("ChannelGrid")).Any(element => Validation.GetHasError(element) && Validation.GetErrorTemplate(element) is not null), "Read-only overview has misleading field error adorners");
                var feedback = (TextBlock)dialog.FindName("ValidationMessage");
                ((Button)dialog.FindName("ApplyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle();
                Require(feedback.Text.Contains("耦合方式"), "Apply did not identify unsupported coupling");
                await Capture(dialog, "unsupported-coupling-visible", (FrameworkElement)dialog.FindName("CouplingField"));
                var channelName = edit.SelectedChannel.Name; edit.SelectedChannel.Name = "";
                coupling.SelectedItem = InputCoupling.AC; await Idle();
                Require(!Validation.GetHasError(coupling), "Coupling correction retained an error");
                Require(feedback.Text.StartsWith("通道 2：") && !feedback.Text.Contains("耦合方式"), "Apply feedback retained the resolved coupling error");
                Require(Validation.GetHasError((TextBox)dialog.FindName("ChannelName")), "Invalid name lost its editable-field marker");
                Require(!Descendants((DataGrid)dialog.FindName("ChannelGrid")).Any(element => Validation.GetHasError(element) && Validation.GetErrorTemplate(element) is not null), "Read-only text has misleading field error adorners");
                await Capture(dialog, "remaining-name-error", feedback);
                ((TextBox)dialog.FindName("ChannelName")).Text = channelName; await Idle();
                Require(feedback.Text.Length == 0 && edit.Channels.All(c => !c.HasErrors), "Corrected channel retained stale apply feedback");
                await Capture(dialog, "coupling-corrected", coupling); vm.ApplySignalSetup(edit.Snapshot());
            }
            finally { dialog.Close(); }
            await Idle(); Require(start.IsEnabled && !vm.SignalSetupSummary.Contains("DC"), "Summary disagrees with applied AC");
            Require(provider.OpenCalls == 0, "Configuration caused acquisition");
            await vm.StartSignalRecordingAsync(Path.Combine(output, "generated-ac.mtsignal")); Require(!vm.HasError, vm.ErrorMessage);
            Require(await vm.SaveProjectAsync(Path.Combine(output, "ac.mtproj")), vm.ErrorMessage);
            Require(await vm.OpenProjectAsync(Path.Combine(output, "ac.mtproj")), vm.ErrorMessage);
            Require(vm.SignalCaptureSetup.Channels.All(c => c.Input?.Coupling == InputCoupling.AC), "Reopening lost AC");
            await ValidateChannelErrorFocus(output, screenshots);
            Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", RealHardwareCalls = 0,
                BindingErrors = errors.Messages, Screenshots = screenshots, SystemClipboardModified = false,
                FixtureOpenCalls = provider.OpenCalls, FixtureDisposeCalls = provider.DisposeCalls, ProjectReopened = true, ChannelErrorFocusChecked = true,
                Scope = "Actual WPF main and channel windows; current, physical mapping, unsupported coupling, live apply feedback, error-field focus and visibility, correction and applied AC persistence" }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Device setup consistency UI passed: " + output);

            async Task MainCapture(string name)
            {
                if (!((FrameworkElement)view.FindName("SettingsPane")).IsVisible)
                { ((Button)view.FindName("ParametersToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle(); }
                await Capture(main, name, error.IsVisible ? error : (FrameworkElement)view.FindName("ConfigureChannels"));
            }
        }
        finally
        {
            main.DataContext = null; vm.DisposeSignals(); main.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previous;
        }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); main.UpdateLayout(); }
        async Task Capture(Window window, string name, FrameworkElement focus)
        {
            foreach (var width in new[] { 1200, 760 })
            {
                var height = width == 760 ? 600 : 820; window.Width = width; window.Height = height; await Idle(); window.UpdateLayout();
                if (window == main)
                {
                    var captureView = Descendants(main).OfType<SignalCaptureView>().Single();
                    if (!((FrameworkElement)captureView.FindName("SettingsPane")).IsVisible)
                    { ((Button)captureView.FindName("ParametersToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle(); }
                }
                focus.BringIntoView(); await Idle();
                var bounds = focus.TransformToAncestor(window).TransformBounds(new Rect(focus.RenderSize));
                Require(focus.IsVisible && bounds.Top > 0 && bounds.Bottom <= height && bounds.Width > 100, $"Configuration feedback clipped: {name}, {width}, {bounds}");
                var path = Path.Combine(output, $"{name}-{width}.png"); await RenderVersionWindow(window, path, width, height); screenshots.Add(path);
            }
        }
    }
}
