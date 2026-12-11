using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData("detach", false)][InlineData("detach", true)]
    [InlineData("remove", false)][InlineData("remove", true)]
    [InlineData("replace", false)][InlineData("replace", true)]
    public Task SensorArchiveSurvivesChannelErrorsDuringRemoval(string action, bool newSensor) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = FixtureHardware.CreateModel(); var applied = ConfigureSensors(vm);
        var editor = vm.CreateSignalSetupEditor(); var channel = editor.SelectedChannel;
        if (newSensor) { editor.NewSensor(); channel.SensorName = "新力锤"; }
        channel.Calibration.SensitivityText = "21";
        var expected = editor.Snapshot().Channels[0].Sensor!;
        var window = new SignalSetupWindow(editor) { Left = -10000, Top = -10000, ShowActivated = false,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        try
        {
            window.Show(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            ((TextBox)window.FindName("ChannelName")).Text = "";
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); Assert.True(channel.HasErrors);
            switch (action)
            {
                case "detach": ((Button)window.FindName("DetachSensor")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); break;
                case "replace": ((Button)window.FindName("ReplaceSensor")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); break;
                case "remove": editor.RemoveChannel(); break;
            }
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.Equal(expected, Assert.Single(editor.SensorChoices, c => c.ComponentId == expected.ComponentId).Sensor);
            Assert.Equal(applied.Channels, vm.SignalCaptureSetup.Channels); Assert.Null(window.Result);
            Assert.DoesNotContain(expected, vm.SignalSensors.Components);
            if (action != "remove") channel.Name = applied.Channels[0].Name;
            else editor.AddChannel();
            editor.SelectedComponentId = expected.ComponentId; editor.BindSelectedSensor();
            Assert.Equal(expected, editor.Snapshot().Channels.Single(c => c.Sensor?.ComponentId == expected.ComponentId).Sensor);
            ApplyCatalog(vm, editor);
            Assert.True(await vm.SaveProjectAsync(files.Path("retained.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("retained.mtproj")), vm.ErrorMessage);
            Assert.Contains(expected, vm.SignalSensors.Components);
            Assert.Equal(expected, vm.SignalCaptureSetup.Channels.Single(c => c.Sensor?.ComponentId == expected.ComponentId).Sensor);
        }
        finally { window.Close(); vm.DisposeSignals(); }
    });
    [Theory][InlineData("point")][InlineData("input")][InlineData("excitation")]
    public Task SensorArchiveDoesNotDependOnChannelMappingOrConditioning(string error) => OnDispatcher(() =>
    {
        var vm = FixtureHardware.CreateModel(); ConfigureSensors(vm); var editor = vm.CreateSignalSetupEditor(); var channel = editor.SelectedChannel;
        try
        {
            channel.Calibration.SensitivityText = "25"; var expected = editor.Snapshot().Channels[0].Sensor!;
            switch (error)
            {
                case "point": channel.Point = "P1\t"; break;
                case "input": channel.PhysicalChannel = editor.Channels[1].PhysicalChannel; break;
                case "excitation": channel.ExcitationAmps = .003; break;
            }
            editor.DetachSensor();
            Assert.Equal(expected, Assert.Single(editor.SensorChoices, c => c.ComponentId == expected.ComponentId).Sensor);
            Assert.True(channel.HasErrors); Assert.Throws<ArgumentException>(() => editor.Snapshot());
        }
        finally { vm.DisposeSignals(); }
        return Task.CompletedTask;
    });

    [Theory][InlineData("name")][InlineData("component")][InlineData("model")][InlineData("serial")][InlineData("sensitivity")]
    public Task InvalidSensorDraftDoesNotOverwriteArchiveWhenUnbound(string error) => OnDispatcher(() =>
    {
        var vm = FixtureHardware.CreateModel(); var applied = ConfigureSensors(vm); var editor = vm.CreateSignalSetupEditor(); var channel = editor.SelectedChannel;
        try
        {
            channel.Calibration.SensitivityText = "25";
            switch (error)
            {
                case "name": channel.SensorName = "\t新名称"; break;
                case "component": channel.Component = "\t新分量"; break;
                case "model": channel.SensorModel = "\t新型号"; break;
                case "serial": channel.SensorSerial = "\t新编号"; break;
                case "sensitivity": channel.Calibration.SensitivityText = ""; break;
            }
            Assert.True(channel.HasErrors); editor.DetachSensor();
            Assert.Equal(applied.Channels[0].Sensor, editor.SnapshotCatalog().Components.Single(c => c.ComponentId == applied.Channels[0].Sensor!.ComponentId));
            Assert.Null(editor.Snapshot().Channels[0].Sensor);
        }
        finally { vm.DisposeSignals(); }
        return Task.CompletedTask;
    });
}
