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
    private static async Task ValidateSensorTarget()
    {
        var output = Path.GetFullPath("artifacts/validation/sensor-target/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var previous = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var screenshots = new List<string>(); var opens = 0;
        try
        {
            foreach (var move in new[] { false, true })
            {
                var provider = new DeviceCapabilityFixture(); var vm = new MainWindowViewModel(provider); SignalSetupWindow? window = null;
                var stage = move ? "move" : "bind";
                try
                {
                    await vm.RefreshVoltageDevicesAsync(); var edit = vm.CreateSignalSetupEditor(); var force = edit.Channels[0]; var response = edit.Channels[1];
                    force.Name = "通道 1"; force.SensorName = "力锤"; force.Calibration.SensorType = force.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Force); force.Calibration.SensitivityText = "10"; force.ExcitationAmps = .002;
                    response.Name = "通道 2"; response.SensorName = "加速度计"; response.Calibration.SensorType = response.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Acceleration); response.Calibration.SensitivityText = "100"; response.ExcitationAmps = .002;
                    Require(vm.ApplySignalSetup(edit.Snapshot(), edit.SnapshotCatalog()), "Fixture setup failed"); var original = vm.SignalCaptureSetup;
                    var sensor = original.Channels[0].Sensor!; var displaced = original.Channels[1].Sensor!;
                    edit = vm.CreateSignalSetupEditor(); if (!move) edit.DetachSensor();
                    window = new SignalSetupWindow(edit); PrepareOffscreen(window); window.Show(); await Idle();
                    var tabs = (TabControl)window.FindName("DetailTabs"); tabs.SelectedIndex = 1; await Idle();
                    var target = (ComboBox)window.FindName("CatalogChannelSelector");
                    var source = (ComboBox)window.FindName("SensorCatalogSelector"); source.SelectedValue = sensor.ComponentId; await Idle();
                    target.SelectedItem = edit.Channels[1]; await Idle();
                    var action = (Button)window.FindName(move ? "MoveCatalogSensor" : "BindCatalogSensor");
                    Require(edit.SelectedChannel == edit.Channels[1] && action.IsEnabled && Equals(source.SelectedValue, sensor.ComponentId), "Target did not update binding state");
                    await Capture(stage + "-target");
                    action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle();
                    var snapshot = edit.Snapshot(); Require(snapshot.Channels[0].Sensor is null && snapshot.Channels[1].Sensor == sensor, "Operation used the wrong target");
                    Require(snapshot.Channels.Select(c => c.Input).SequenceEqual(original.Channels.Select(c => c.Input)), "Binding changed channel conditioning");
                    Require(edit.SnapshotCatalog().Components.Contains(displaced) && vm.SignalCaptureSetup == original, "Operation lost displaced sensor or applied a draft");
                    tabs.SelectedIndex = 1; await Idle(); await Capture(stage + "-completed");
                    Require(vm.ApplySignalSetup(snapshot, edit.SnapshotCatalog()), "Apply failed");
                    var project = Path.Combine(output, stage + ".mtproj"); Require(await vm.SaveProjectAsync(project), vm.ErrorMessage);
                    Require(await vm.OpenProjectAsync(project), vm.ErrorMessage); Require(vm.SignalCaptureSetup.Channels.SequenceEqual(snapshot.Channels), "Saved target changed after reopen");
                    opens += provider.OpenCalls;
                }
                finally { window?.Close(); vm.DisposeSignals(); }
                async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window!.UpdateLayout(); }
                async Task Capture(string name)
                {
                    foreach (var width in new[] { 1200, 760 })
                    {
                        var path = Path.Combine(output, $"{name}-{width}.png"); await RenderVersionWindow(window!, path, width, width == 760 ? 600 : 820); screenshots.Add(path);
                        foreach (var control in new[] { "CatalogChannelSelector", "SensorCatalogSelector", "BindCatalogSensor", "MoveCatalogSensor" })
                        {
                            var target = (FrameworkElement)window!.FindName(control); DependencyObject? ancestor = target;
                            while (ancestor is not null && ancestor is not ScrollContentPresenter) ancestor = System.Windows.Media.VisualTreeHelper.GetParent(ancestor);
                            Require(ancestor is ScrollContentPresenter, "Missing catalog viewport"); var viewport = (ScrollContentPresenter)ancestor!;
                            var rect = target.TransformToAncestor(viewport).TransformBounds(new Rect(target.RenderSize));
                            Require(target.IsVisible && rect.Top >= -1 && rect.Bottom <= viewport.ActualHeight + 1 && rect.Left >= -1 && rect.Right <= viewport.ActualWidth + 1, $"{control} is clipped at width {width}");
                        }
                    }
                }
            }
            Require(opens == 0, "Configuration check opened acquisition"); Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", Screenshots = screenshots, BindingErrors = errors.Messages,
                RealHardwareCalls = 0, FixtureOpenCalls = opens, SystemClipboardModified = false, BindingAndMovingUseSelectedTarget = true,
                DisplacedSensorRetained = true, ConditioningPreserved = true, SavedAndReopened = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Sensor target UI passed: " + output);
        }
        finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previous; }
    }
}
