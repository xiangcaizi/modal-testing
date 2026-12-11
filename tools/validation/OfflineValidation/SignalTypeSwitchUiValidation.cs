using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateSignalTypeSwitch()
    {
        var output = Path.GetFullPath("artifacts/validation/signal-type-switch/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var previous = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var provider = new DeviceCapabilityFixture(); var vm = new MainWindowViewModel(provider); SignalSetupWindow? window = null;
        var screenshots = new List<string>();
        try
        {
            await vm.RefreshVoltageDevicesAsync(); var edit = vm.CreateSignalSetupEditor();
            var force = edit.SelectedChannel; force.Name = "力锤"; force.SensorName = "测试力锤"; force.SensorModel = "已保存的型号";
            force.Calibration.SensorType = force.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Force);
            force.Calibration.SensitivityText = "10"; force.ExcitationAmps = .002;
            Require(vm.ApplySignalSetup(edit.Snapshot(), edit.SnapshotCatalog()), "Fixture setup failed");
            var original = vm.SignalCaptureSetup; var sensor = original.Channels[0].Sensor!;
            edit = vm.CreateSignalSetupEditor(); force = edit.SelectedChannel;
            window = new SignalSetupWindow(edit); PrepareOffscreen(window); window.Show(); await Idle();
            var model = (TextBox)window.FindName("SensorModel"); var type = (ComboBox)window.FindName("SensorTypeSelector");
            var feedback = (TextBlock)window.FindName("ValidationMessage");
            model.Text = "型号\t内容";
            ((Button)window.FindName("ApplyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle();
            Require(force.HasErrors && feedback.Text.Length > 0, "Invalid sensor draft was accepted");
            await Capture("invalid-sensor", model);
            type.SelectedItem = force.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Voltage); await Idle();
            Require(!model.IsVisible && !force.HasErrors && feedback.Text.Length == 0, "Hidden sensor errors still block voltage");
            Require(edit.Snapshot().Channels[0].Sensor is null && edit.Snapshot().Channels[0].Input == original.Channels[0].Input, "Voltage changed input conditioning");
            await Capture("voltage-ready", type);
            type.SelectedItem = force.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Force); await Idle();
            Require(model.IsVisible && Validation.GetHasError(model) && model.Text == "型号\t内容", "Returning to sensor lost draft validation");
            await Capture("sensor-draft-returned", model);
            type.SelectedItem = force.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Voltage); await Idle();
            var voltage = edit.Snapshot(); Require(vm.ApplySignalSetup(voltage, edit.SnapshotCatalog()), "Voltage apply failed");
            var voltagePath = Path.Combine(output, "voltage.mtproj"); Require(await vm.SaveProjectAsync(voltagePath), vm.ErrorMessage);
            Require(await vm.OpenProjectAsync(voltagePath), vm.ErrorMessage);
            Require(vm.SignalCaptureSetup.Channels[0].Sensor is null && vm.SignalSensors.Components.Contains(sensor), "Voltage reopen lost the saved sensor");
            window.Close(); edit = vm.CreateSignalSetupEditor(); force = edit.SelectedChannel;
            window = new SignalSetupWindow(edit); PrepareOffscreen(window); window.Show(); await Idle();
            ((TabControl)window.FindName("DetailTabs")).SelectedIndex = 1; await Idle();
            ((ComboBox)window.FindName("SensorCatalogSelector")).SelectedValue = sensor.ComponentId; await Idle();
            var bind = (Button)window.FindName("BindCatalogSensor"); Require(bind.IsEnabled, "Saved unbound sensor could not be restored");
            bind.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle();
            Require(edit.Snapshot().Channels[0].Sensor == sensor && edit.Snapshot().Channels[0].Input == original.Channels[0].Input, "Catalog restore changed sensor or input");
            await Capture("catalog-restored", (TextBox)window.FindName("SensorModel"));
            Require(vm.ApplySignalSetup(edit.Snapshot(), edit.SnapshotCatalog()), "Restored sensor apply failed");
            var reboundPath = Path.Combine(output, "rebound.mtproj"); Require(await vm.SaveProjectAsync(reboundPath), vm.ErrorMessage);
            Require(await vm.OpenProjectAsync(reboundPath), vm.ErrorMessage);
            Require(vm.SignalCaptureSetup.Channels[0].Sensor == sensor && vm.SignalCaptureSetup.Channels[0].Input == original.Channels[0].Input, "Rebinding did not survive save/reopen");
            Require(provider.OpenCalls == 0, "A configuration check opened acquisition");
            Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", RealHardwareCalls = 0,
                FixtureOpenCalls = provider.OpenCalls, BindingErrors = errors.Messages, Screenshots = screenshots, SystemClipboardModified = false,
                VoltageSavedAndReopened = true, CatalogReboundAndReopened = true, ChannelConditioningPreserved = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal type switch UI passed: " + output);
        }
        finally
        {
            window?.Close(); vm.DisposeSignals();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previous;
        }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window!.UpdateLayout(); }
        async Task Capture(string name, FrameworkElement target)
        {
            foreach (var width in new[] { 1200, 760 })
            {
                var height = width == 760 ? 600 : 820; window!.Width = width; window.Height = height; await Idle();
                if (Validation.GetHasError(target))
                    ((Button)window.FindName("ApplyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else target.BringIntoView();
                await Idle();
                var path = Path.Combine(output, $"{name}-{width}.png"); await RenderVersionWindow(window, path, width, height); screenshots.Add(path);
            }
        }
    }
}
