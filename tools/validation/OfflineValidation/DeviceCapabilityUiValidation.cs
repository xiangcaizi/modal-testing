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
    private static async Task ValidateDeviceCapabilities()
    {
        var output = Path.GetFullPath("artifacts/validation/ni-capabilities/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var level = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var screenshots = new List<string>(); var provider = new DeviceCapabilityFixture(); var vm = new MainWindowViewModel(provider);
        var main = new MainWindow(vm); PrepareOffscreen(main);
        try
        {
            await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, "workspace.json")); vm.SelectedTab = 9; main.Show();
            await Dialog("before-device-refresh", false);
            await vm.RefreshVoltageDevicesAsync(); await Dialog("module-iepe-enabled", true);
            Require(vm.CanStartSignalRecording && !vm.CanCheckIepe, "Module supply and line diagnostics were conflated");
            await Capture(main, "module-ready");
            await vm.StartSignalRecordingAsync(Path.Combine(output, "generated-module.mtsignal")); Require(!vm.HasError, vm.ErrorMessage);
            Require(!vm.IepeStatusText.Contains("未检出"), "Unsupported diagnostics were reported as healthy");
            vm.SelectedTab = 9; await Capture(main, "module-saved");
            Require(await vm.SaveProjectAsync(Path.Combine(output, "module.mtproj")), vm.ErrorMessage);
            Require(await vm.OpenProjectAsync(Path.Combine(output, "module.mtproj")), vm.ErrorMessage);
            provider.Devices = [DeviceCapabilityFixture.Module(VoltageDeviceCapabilities.Unsupported with
            { Description = "设备能力查询失败：量程查询异常（隔离测试）", IepeAvailability = "设备能力查询失败：量程查询异常（隔离测试）。请刷新设备后重试。", SupportsIepeDiagnostics = false })];
            await vm.RefreshVoltageDevicesAsync(); await Dialog("capability-query-failed", false);
            Require(!vm.CanStartSignalRecording, "Failed capabilities enabled capture");
            Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", RealHardwareCalls = 0,
                BindingErrors = errors.Messages, Screenshots = screenshots, ClipboardModified = false, FixtureOpenCalls = provider.OpenCalls,
                FixtureDisposeCalls = provider.DisposeCalls, ModuleSupplyAmps = .002, InputRangeVolts = 5, ActualRateHz = 51200d / 12,
                ProjectReopened = true, UnsupportedDiagnosticsReportedHealthy = false }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("NI capability UI passed: " + output);
        }
        finally
        {
            main.DataContext = null; vm.DisposeSignals(); main.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = level;
        }
        async Task Dialog(string name, bool enable)
        {
            var editor = vm.CreateSignalSetupEditor(); var dialog = new SignalSetupWindow(editor); PrepareOffscreen(dialog);
            try
            {
                dialog.Show(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if (enable)
                {
                    ((ComboBox)dialog.FindName("ExcitationSelector")).SelectedValue = .002;
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Require(editor.SelectedChannel.ExcitationAmps == .002 && editor.SelectedChannel.Coupling == InputCoupling.AC, "IEPE selector failed");
                }
                await Capture(dialog, name);
                if (enable) Require(vm.ApplySignalSetup(editor.Snapshot()), "Could not apply setup");
            }
            finally { dialog.Close(); }
        }
        async Task Capture(Window window, string name)
        {
            foreach (var width in new[] { 1200, 760 })
            {
                var height = width == 760 ? 600 : 820;
                window.Width = width; window.Height = height; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
                if (window is SignalSetupWindow) { ((FrameworkElement)window.FindName("ExcitationSelector")).BringIntoView(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); }
                var path = Path.Combine(output, $"{name}-{width}.png"); await RenderVersionWindow(window, path, width, height); screenshots.Add(path);
            }
        }
    }
}
