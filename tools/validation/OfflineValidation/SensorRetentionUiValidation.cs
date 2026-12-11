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
    private static async Task ValidateSensorRetention()
    {
        var directory = Path.GetFullPath("artifacts/validation/sensor-retention/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(directory);
        var errors = new BindingErrors(); var previous = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var screenshots = new List<string>(); var opens = 0;
        try
        {
            foreach (var newSensor in new[] { false, true })
            {
                var provider = new DeviceCapabilityFixture(); var vm = new MainWindowViewModel(provider); SignalSetupWindow? window = null;
                var stage = newSensor ? "new" : "edited";
                try
                {
                    await vm.RefreshVoltageDevicesAsync(); var edit = vm.CreateSignalSetupEditor(); var channel = edit.SelectedChannel;
                    channel.Name = "力锤通道"; channel.SensorName = "原有力锤";
                    channel.Calibration.SensorType = channel.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Force);
                    channel.Calibration.SensitivityText = "10"; channel.ExcitationAmps = .002;
                    Require(vm.ApplySignalSetup(edit.Snapshot(), edit.SnapshotCatalog()), "Fixture setup failed");
                    var original = vm.SignalCaptureSetup; edit = vm.CreateSignalSetupEditor(); channel = edit.SelectedChannel;
                    if (newSensor) { edit.NewSensor(); channel.SensorName = "新建力锤"; }
                    channel.Calibration.SensitivityText = "21"; var expected = edit.Snapshot().Channels[0].Sensor!;
                    window = new SignalSetupWindow(edit); PrepareOffscreen(window); window.Show(); await Idle();
                    ((TextBox)window.FindName("ChannelName")).Text = ""; await Idle();
                    ((Button)window.FindName("DetachSensor")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle();
                    Require(channel.HasErrors && vm.SignalCaptureSetup == original, "Unbinding changed the applied setup or cleared channel errors");
                    ((TabControl)window.FindName("DetailTabs")).SelectedIndex = 1; await Idle();
                    ((ComboBox)window.FindName("SensorCatalogSelector")).SelectedValue = expected.ComponentId; await Idle();
                    Require(edit.CanBindSensor && edit.SensorChoices.Single(c => c.ComponentId == expected.ComponentId).Sensor == expected, "Valid sensor edits were lost");
                    await Capture(stage + "-retained");
                    channel.Name = "力锤通道";
                    Require(vm.ApplySignalSetup(edit.Snapshot(), edit.SnapshotCatalog()), "Detached setup apply failed");
                    var path = Path.Combine(directory, stage + "-detached.mtproj"); Require(await vm.SaveProjectAsync(path), vm.ErrorMessage);
                    Require(await vm.OpenProjectAsync(path), vm.ErrorMessage);
                    Require(vm.SignalCaptureSetup.Channels[0].Sensor is null && vm.SignalSensors.Components.Contains(expected), "Detached archive did not survive reopening");
                    window.Close(); edit = vm.CreateSignalSetupEditor(); channel = edit.SelectedChannel;
                    window = new SignalSetupWindow(edit); PrepareOffscreen(window); window.Show(); await Idle();
                    ((TabControl)window.FindName("DetailTabs")).SelectedIndex = 1; await Idle();
                    ((ComboBox)window.FindName("SensorCatalogSelector")).SelectedValue = expected.ComponentId; await Idle();
                    ((Button)window.FindName("BindCatalogSensor")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle();
                    Require(edit.Snapshot().Channels[0].Sensor == expected && edit.Snapshot().Channels[0].Input == original.Channels[0].Input, "Rebinding changed sensor or conditioning");
                    await Capture(stage + "-rebound");
                    Require(vm.ApplySignalSetup(edit.Snapshot(), edit.SnapshotCatalog()), "Rebound setup apply failed");
                    path = Path.Combine(directory, stage + "-rebound.mtproj"); Require(await vm.SaveProjectAsync(path), vm.ErrorMessage);
                    Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); Require(vm.SignalCaptureSetup.Channels[0].Sensor == expected, "Rebound setup did not survive reopening");
                    opens += provider.OpenCalls;
                }
                finally { window?.Close(); vm.DisposeSignals(); }
                async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window!.UpdateLayout(); }
                async Task Capture(string name)
                {
                    foreach (var width in new[] { 1200, 760 })
                    {
                        var height = width == 760 ? 600 : 820;
                        window!.Width = width; window.Height = height; await Idle();
                        if (name.EndsWith("-rebound", StringComparison.Ordinal))
                        {
                            var field = (FrameworkElement)window.FindName("SensitivityValue");
                            ((FrameworkElement)((FrameworkElement)field.Parent).Parent).BringIntoView(); await Idle();
                        }
                        var path = Path.Combine(directory, $"{name}-{width}.png");
                        await RenderVersionWindow(window, path, width, height); screenshots.Add(path);
                    }
                }
            }
            Require(opens == 0, "Configuration check opened acquisition"); Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new { Status = "passed", Screenshots = screenshots,
                BindingErrors = errors.Messages, RealHardwareCalls = 0, FixtureOpenCalls = opens, SystemClipboardModified = false,
                NewAndEditedSensorsRetained = true, DetachedAndReboundSavedAndReopened = true, ChannelConditioningPreserved = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Sensor retention UI passed: " + directory);
        }
        finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previous; }
    }
}
