using System.IO;
using System.Windows;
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
    [Theory]
    [InlineData("binding")] [InlineData("current")] [InlineData("coupling")] [InlineData("count")]
    public Task ChangedDeviceSetupDisablesCaptureAndCheckBeforeOpeningAFile(string mismatch) => OnDispatcher(async () =>
    {
        using var files = new Files();
        var initial = DeviceCapabilityFixture.ModuleCapabilities with { SupportsIepeDiagnostics = true };
        var provider = new DeviceCapabilityFixture { Devices = [DeviceCapabilityFixture.Module(initial)] };
        var vm = new MainWindowViewModel(provider); var view = new SignalCaptureView { DataContext = vm };
        try
        {
            await vm.RefreshVoltageDevicesAsync(); var edit = vm.CreateSignalSetupEditor();
            edit.SelectedChannel.ExcitationAmps = .002;
            var configured = edit.Snapshot();
            if (mismatch == "coupling") configured = new(configured.Id, configured.Revision,
                configured.Channels.Select((c, i) => i == 1 ? c with { Input = new(InputCoupling.DC) } : c).ToArray());
            vm.ApplySignalSetup(configured); Layout(view);
            Assert.True(vm.CanStartSignalRecording); Assert.True(vm.CanCheckIepe);
            var next = mismatch switch
            {
                "current" => initial with { IepeCurrentAmps = .0021, SupportedIepeCurrents = new[] { .0021 } },
                "coupling" => initial with { SupportedCouplings = new[] { InputCoupling.AC } },
                "count" => initial with { MaximumChannels = 1 },
                _ => initial
            };
            provider.Devices = [DeviceCapabilityFixture.Module(next, mismatch == "binding" ? "cDAQ1Mod2" : "cDAQ1Mod1")];
            await vm.RefreshVoltageDevicesAsync(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.False(vm.CanStartSignalRecording); Assert.False(vm.CanCheckIepe);
            Assert.NotEmpty(vm.SignalCaptureSetupError);
            Assert.False(((Button)view.FindName("StartRecording")).IsEnabled);
            Assert.False(((Button)view.FindName("CheckIepe")).IsEnabled);
            Assert.Equal(vm.SignalCaptureSetupError, ((TextBlock)view.FindName("CaptureSetupError")).Text);
            var path = files.Path("must-not-create.mtsignal");
            await vm.StartSignalRecordingAsync(path); await vm.CheckIepeAsync();
            Assert.Equal(0, provider.OpenCalls); Assert.False(File.Exists(path));
            var repair = vm.CreateSignalSetupEditor();
            while (repair.Channels.Count > next.MaximumChannels) { repair.SelectedChannel = repair.Channels.Last(); repair.RemoveChannel(); }
            for (var i = 0; i < repair.Channels.Count; i++)
            {
                var row = repair.Channels[i]; row.PhysicalChannel = repair.AvailableInputs[i];
                if (!next.Couplings.Contains(row.Coupling)) row.Coupling = next.Couplings[0];
                if (row.ExcitationAmps > 0) row.ExcitationAmps = next.IepeCurrents[0];
            }
            Assert.True(vm.ApplySignalSetup(repair.Snapshot())); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.Empty(vm.SignalCaptureSetupError); Assert.True(vm.CanStartSignalRecording); Assert.True(vm.CanCheckIepe);
            Assert.True(((Button)view.FindName("StartRecording")).IsEnabled); Assert.True(((Button)view.FindName("CheckIepe")).IsEnabled);
            Assert.Equal(Visibility.Collapsed, ((TextBlock)view.FindName("CaptureSetupError")).Visibility);
        }
        finally { view.DataContext = null; vm.DisposeSignals(); }
    });

    [Fact]
    public Task FixedAcDefaultMatchesSummaryAppliedSetupRecordingAndReopenedProject() => OnDispatcher(async () =>
    {
        using var files = new Files();
        var provider = new DeviceCapabilityFixture { Devices = [DeviceCapabilityFixture.Module(DeviceCapabilityFixture.ModuleCapabilities with { SupportedCouplings = new[] { InputCoupling.AC } })] };
        var vm = new MainWindowViewModel(provider); var fresh = new MainWindowViewModel(provider);
        try
        {
            await vm.RefreshVoltageDevicesAsync();
            Assert.Contains("AC", vm.SignalSetupSummary); Assert.DoesNotContain("DC", vm.SignalSetupSummary);
            var editor = vm.CreateSignalSetupEditor(); Assert.Equal(InputCoupling.AC, editor.SelectedChannel.Coupling);
            Assert.True(vm.ApplySignalSetup(editor.Snapshot()));
            Assert.All(vm.SignalCaptureSetup.Channels, c => Assert.Equal(InputCoupling.AC, c.Input?.Coupling));
            await vm.StartSignalRecordingAsync(files.Path("ac.mtsignal")); Assert.False(vm.HasError, vm.ErrorMessage);
            using (var reader = await SignalFileReader.OpenAsync(vm.SignalFilePath))
            {
                Assert.All(reader.Header.Channels, c => Assert.Equal("AC", c.Coupling));
                Assert.All(reader.Header.Configuration!.Setup.Channels, c => Assert.Equal(InputCoupling.AC, c.Input?.Coupling));
            }
            Assert.True(await vm.SaveProjectAsync(files.Path("ac.mtproj")));
            Assert.True(await fresh.OpenProjectAsync(files.Path("ac.mtproj")));
            Assert.All(fresh.SignalCaptureSetup.Channels, c => Assert.Equal(InputCoupling.AC, c.Input?.Coupling));
            Assert.DoesNotContain("DC", fresh.SignalSetupSummary);
            provider.Devices = [DeviceCapabilityFixture.Module()]; await fresh.RefreshVoltageDevicesAsync();
            Assert.All(fresh.CreateSignalSetupEditor().Channels, c => Assert.Equal(InputCoupling.AC, c.Coupling));
        }
        finally { vm.DisposeSignals(); fresh.DisposeSignals(); }
    });

    [Fact]
    public Task UnsupportedSavedCouplingRemainsVisibleUntilExplicitlyCorrected() => OnDispatcher(async () =>
    {
        var provider = new DeviceCapabilityFixture(); var vm = new MainWindowViewModel(provider); SignalSetupWindow? dialog = null;
        try
        {
            await vm.RefreshVoltageDevicesAsync(); var setup = vm.SignalCaptureSetup;
            vm.ApplySignalSetup(new(setup.Id, setup.Revision + 1, setup.Channels.Select(c => c with { Input = new(InputCoupling.DC) }).ToArray()));
            provider.Devices = [DeviceCapabilityFixture.Module(DeviceCapabilityFixture.ModuleCapabilities with { SupportedCouplings = new[] { InputCoupling.AC } })];
            await vm.RefreshVoltageDevicesAsync(); var editor = vm.CreateSignalSetupEditor();
            dialog = new SignalSetupWindow(editor) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false };
            dialog.Show(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var coupling = (ComboBox)dialog.FindName("InputCouplingSelector");
            Assert.Equal(InputCoupling.DC, coupling.SelectedItem);
            Assert.False(Validation.GetHasError((ComboBox)dialog.FindName("ChannelSelector")));
            Assert.False(Validation.GetHasError((DataGrid)dialog.FindName("ChannelGrid")));
            Assert.DoesNotContain(SortChildren((DataGrid)dialog.FindName("ChannelGrid")),
                element => Validation.GetHasError(element) && Validation.GetErrorTemplate(element) is not null);
            Assert.True(Validation.GetHasError(coupling)); Assert.Throws<ArgumentException>(() => editor.Snapshot());
            coupling.SelectedItem = InputCoupling.AC; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.False(Validation.GetHasError(coupling)); Assert.Equal(InputCoupling.AC, editor.SelectedChannel.Coupling);
            Assert.Equal(InputCoupling.DC, vm.SignalCaptureSetup.Channels[0].Input!.Coupling);
        }
        finally { dialog?.Close(); vm.DisposeSignals(); }
    });

    [Fact]
    public Task MixedExplicitAndAutomaticInputMappingCannotCaptureDuplicateInput() => OnDispatcher(async () =>
    {
        var vm = new MainWindowViewModel(new DeviceCapabilityFixture());
        try
        {
            await vm.RefreshVoltageDevicesAsync(); var setup = vm.SignalCaptureSetup;
            vm.ApplySignalSetup(new(setup.Id, setup.Revision + 1, setup.Channels.Select((c, i) => i == 0 ? c with { InputChannel = "cDAQ1Mod1/ai1" } : c).ToArray()));
            Assert.False(vm.CanStartSignalRecording); Assert.Contains("不同的物理输入", vm.SignalCaptureSetupError);
            var editor = vm.CreateSignalSetupEditor(); editor.Channels[1].PhysicalChannel = "cDAQ1Mod1/ai0";
            vm.ApplySignalSetup(editor.Snapshot()); Assert.Empty(vm.SignalCaptureSetupError); Assert.True(vm.CanStartSignalRecording);
        }
        finally { vm.DisposeSignals(); }
    });
}
