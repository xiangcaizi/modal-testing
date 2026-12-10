using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task MissingDeviceExplainsWhyIepeHasNoOnChoice() => OnDispatcher(() =>
    {
        var vm = new MainWindowViewModel(new DeviceCapabilityFixture());
        try
        {
            var editor = vm.CreateSignalSetupEditor(); Assert.Contains("尚未选择设备", editor.DeviceStatus);
            Assert.False(editor.SelectedChannel.CanSelectExcitation); Assert.Contains("刷新 NI 设备", editor.SelectedChannel.PowerHelp);
        }
        finally { vm.DisposeSignals(); }
        return Task.CompletedTask;
    });
    [Fact]
    public Task RefreshAndWpfSelectionEnableModuleIepeAndSaveRequestedActualRates() => OnDispatcher(async () =>
    {
        using var files = new Files(); var provider = new DeviceCapabilityFixture(); var vm = new MainWindowViewModel(provider); SignalSetupWindow? window = null;
        try
        {
            await vm.RefreshVoltageDevicesAsync(); var editor = vm.CreateSignalSetupEditor();
            window = new SignalSetupWindow(editor) { WindowStartupLocation = System.Windows.WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false }; window.Show(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.Contains("±5", editor.InputRangeSummary); Assert.Contains("cDAQ1Mod1", editor.DeviceStatus);
            var choice = (ComboBox)window.FindName("ExcitationSelector"); Assert.True(choice.IsEnabled);
            choice.SelectedValue = .002; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.Equal(.002, editor.SelectedChannel.ExcitationAmps); Assert.Equal(InputCoupling.AC, editor.SelectedChannel.Coupling);
            Assert.True(vm.ApplySignalSetup(editor.Snapshot())); Assert.True(vm.CanStartSignalRecording);
            Assert.False(vm.CanCheckIepe); Assert.Contains("没有可用", vm.IepeStatusText); await vm.CheckIepeAsync(); Assert.Equal(0, provider.OpenCalls);
            await vm.StartSignalRecordingAsync(files.Path("module.mtsignal")); Assert.False(vm.HasError, vm.ErrorMessage);
            Assert.Equal(1, provider.OpenCalls); Assert.Equal(1, provider.DisposeCalls);
            Assert.All(provider.LastSettings!.Inputs, c => Assert.Equal(5, c.RangeVolts));
            using (var reader = await SignalFileReader.OpenAsync(vm.SignalFilePath))
            {
                Assert.Equal(51200d / 12, reader.Header.ActualRateHz); Assert.Equal(4096, reader.Header.RequestedRateHz); Assert.Equal(1024, reader.SampleCount);
                Assert.Equal(.002, reader.Header.Channels[0].ExcitationAmps); Assert.Equal("cDAQ1Mod1/ai0", reader.Header.Channels[0].PhysicalChannel);
                Assert.All(reader.Header.Channels, c => Assert.Equal(5, c.RangeVolts));
            }
            Assert.DoesNotContain("未检出开路/短路", vm.IepeStatusText);
            Assert.True(await vm.SaveProjectAsync(files.Path("module.mtproj"))); Assert.True(await vm.OpenProjectAsync(files.Path("module.mtproj")));
            Assert.Equal(.002, vm.SignalCaptureSetup.Channels[0].Input!.ExcitationAmps);
        }
        finally { window?.Close(); vm.DisposeSignals(); }
    });
    [Fact]
    public Task RefreshRetainsSelectedModuleAndItsConfiguration() => OnDispatcher(async () =>
    {
        var provider = new DeviceCapabilityFixture { Devices = [DeviceCapabilityFixture.Module(name: "cDAQ1Mod1"), DeviceCapabilityFixture.Module(name: "cDAQ1Mod2")] };
        var vm = new MainWindowViewModel(provider);
        try
        {
            await vm.RefreshVoltageDevicesAsync(); vm.SelectedVoltageDevice = vm.VoltageDevices[1];
            var edit = vm.CreateSignalSetupEditor(); edit.SelectedChannel.ExcitationAmps = .002; vm.ApplySignalSetup(edit.Snapshot());
            provider.Devices = [DeviceCapabilityFixture.Module(name: "cDAQ1Mod1"), DeviceCapabilityFixture.Module(name: "cDAQ1Mod2")];
            await vm.RefreshVoltageDevicesAsync(); Assert.Equal("cDAQ1Mod2", vm.SelectedVoltageDevice!.Name);
            Assert.Equal("cDAQ1Mod2/ai0", vm.SignalCaptureSetup.Channels[0].InputChannel); Assert.Equal(.002, vm.CreateSignalSetupEditor().SelectedChannel.ExcitationAmps);
        }
        finally { vm.DisposeSignals(); }
    });
    [Fact]
    public Task UnsupportedDeviceAndIepeQueryFailureShowDifferentReasons() => OnDispatcher(async () =>
    {
        var provider = new DeviceCapabilityFixture { Devices = [DeviceCapabilityFixture.Module(VoltageDeviceCapabilities.Unsupported with
        { Description = "设备能力查询失败：量程不可读", IepeAvailability = "设备能力查询失败：量程不可读", SupportsIepeDiagnostics = false })] };
        var vm = new MainWindowViewModel(provider);
        try
        {
            await vm.RefreshVoltageDevicesAsync(); Assert.False(vm.CanStartSignalRecording);
            Assert.Contains("量程不可读", vm.CreateSignalSetupEditor().SelectedChannel.PowerHelp);
            provider.Devices = [DeviceCapabilityFixture.Module(DeviceCapabilityFixture.ModuleCapabilities with
            { Supported = false, IepeCurrentAmps = 0, SupportedIepeCurrents = [], IepeAvailability = "IEPE 能力查询失败，暂不可启用" })];
            await vm.RefreshVoltageDevicesAsync(); Assert.False(vm.CanStartSignalRecording);
            Assert.Contains("IEPE 能力查询失败", vm.CreateSignalSetupEditor().SelectedChannel.PowerHelp); Assert.Equal(0, provider.OpenCalls);
        }
        finally { vm.DisposeSignals(); }
    });
    [Fact]
    public Task ModuleLimitsAndFixedCouplingFollowCapabilities() => OnDispatcher(async () =>
    {
        var provider = new DeviceCapabilityFixture { Devices = [DeviceCapabilityFixture.Module(DeviceCapabilityFixture.ModuleCapabilities with { SupportedCouplings = [InputCoupling.AC] })] };
        var vm = new MainWindowViewModel(provider);
        try
        {
            await vm.RefreshVoltageDevicesAsync(); var editor = vm.CreateSignalSetupEditor(); Assert.Equal(InputCoupling.AC, editor.SelectedChannel.Coupling);
            Assert.Single(editor.SelectedChannel.Couplings); editor.AddChannel(); editor.AddChannel(); Assert.False(editor.CanAdd);
            vm.VoltageRate = "1000"; Assert.False(vm.CanStartSignalRecording); Assert.Contains("1651", vm.SignalCaptureRateError);
            vm.VoltageRate = "51201"; Assert.False(vm.CanStartSignalRecording); vm.VoltageRate = "4096"; Assert.True(vm.CanStartSignalRecording);
        }
        finally { vm.DisposeSignals(); }
    });
}
