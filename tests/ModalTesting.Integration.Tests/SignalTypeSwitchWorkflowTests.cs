using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData("SensorName")][InlineData("ComponentName")][InlineData("SensorModel")][InlineData("SensorSerial")]
    public Task VoltageChoiceIgnoresHiddenSensorErrorsAndPreservesChannelSettings(string field) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = FixtureHardware.CreateModel(); var configured = ConfigureSensors(vm);
        var editor = vm.CreateSignalSetupEditor(); var channel = editor.SelectedChannel;
        channel.Coupling = InputCoupling.AC;
        var savedSensor = configured.Channels[0].Sensor!;
        var window = new SignalSetupWindow(editor) { Left = -10000, Top = -10000, ShowActivated = false,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        try
        {
            window.Show(); await Idle();
            var text = (TextBox)window.FindName(field);
            text.Text = "无效\t内容"; await Idle(); Assert.True(channel.HasErrors);
            ((Button)window.FindName("ApplyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle();
            Assert.NotEmpty(((TextBlock)window.FindName("ValidationMessage")).Text);
            var selector = (ComboBox)window.FindName("SensorTypeSelector");
            selector.SelectedItem = channel.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Voltage); await Idle();
            Assert.False(text.IsVisible); Assert.False(channel.HasErrors);
            Assert.Empty(((TextBlock)window.FindName("ValidationMessage")).Text);
            Assert.Null(editor.Snapshot().Channels[0].Sensor);
            Assert.Equal(InputCoupling.AC, channel.Coupling); Assert.Equal(0, channel.ExcitationAmps);
            Assert.Equal(configured.Channels[0].Point, channel.Point); Assert.Equal(configured.Channels[0].Role, channel.Role);
            Assert.Equal(configured.Channels, vm.SignalCaptureSetup.Channels); Assert.Null(window.Result);
            // Returning to a sensor must validate the retained draft; voltage does not silently repair it.
            selector.SelectedItem = channel.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Force); await Idle();
            Assert.True(text.IsVisible && Validation.GetHasError(text)); Assert.Equal("无效\t内容", text.Text);
            Assert.Throws<ArgumentException>(() => editor.Snapshot());
            selector.SelectedItem = channel.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Voltage); await Idle();
            ApplyCatalog(vm, editor);
            Assert.Null(vm.SignalCaptureSetup.Channels[0].Sensor); Assert.Contains(savedSensor, vm.SignalSensors.Components);
            Assert.True(await vm.SaveProjectAsync(files.Path("voltage.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("voltage.mtproj")), vm.ErrorMessage);
            Assert.Null(vm.SignalCaptureSetup.Channels[0].Sensor); Assert.Contains(savedSensor, vm.SignalSensors.Components);
            Assert.Equal(InputCoupling.AC, vm.SignalCaptureSetup.Channels[0].Input!.Coupling);
            var restore = vm.CreateSignalSetupEditor(); restore.SelectedComponentId = savedSensor.ComponentId;
            restore.BindSelectedSensor(); Assert.Equal(savedSensor, restore.Snapshot().Channels[0].Sensor);
            Assert.Equal(InputCoupling.AC, restore.SelectedChannel.Coupling);
        }
        finally { window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });

    [Theory][InlineData("name")][InlineData("point")][InlineData("input")][InlineData("excitation")]
    public Task VoltageChoiceStillValidatesChannelAndHardwareFields(string field) => OnDispatcher(async () =>
    {
        var vm = FixtureHardware.CreateModel(); ConfigureSensors(vm); var editor = vm.CreateSignalSetupEditor();
        var channel = editor.SelectedChannel;
        var window = new SignalSetupWindow(editor) { Left = -10000, Top = -10000, ShowActivated = false,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        try
        {
            window.Show(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            switch (field)
            {
                case "name": channel.Name = ""; break;
                case "point": channel.Point = "P1\t"; break;
                case "input": channel.PhysicalChannel = editor.Channels[1].PhysicalChannel; break;
                case "excitation": channel.ExcitationAmps = .003; break;
            }
            ((ComboBox)window.FindName("SensorTypeSelector")).SelectedItem = channel.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Voltage);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.True(channel.HasErrors); Assert.Throws<ArgumentException>(() => editor.Snapshot());
            Assert.Null(window.Result);
        }
        finally { window.Close(); vm.DisposeSignals(); }
    });

    [Fact]
    public Task VoltageChoiceDoesNotSuppressInvalidIdentityOnAnotherActiveAxis() => OnDispatcher(() =>
    {
        var vm = FixtureHardware.CreateModel(); var configured = ConfigureSensors(vm); var editor = vm.CreateSignalSetupEditor();
        try
        {
            var x = editor.Channels[1]; x.Component = "X";
            editor.AddChannel(); editor.SelectedComponentId = configured.Channels[1].Sensor!.ComponentId; editor.AddSensorComponent();
            var y = editor.SelectedChannel; y.Component = "Y"; y.Calibration.SensitivityText = "110";
            y.SensorSerial = "编号\t";
            y.Calibration.SensorType = y.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Voltage);
            Assert.False(y.HasErrors); Assert.True(x.HasErrors);
            Assert.Contains("序列号", x.ErrorSummary); Assert.Throws<ArgumentException>(() => editor.Snapshot());
            Assert.Same(x, editor.SelectedChannel); Assert.Equal(configured.Channels, vm.SignalCaptureSetup.Channels);
        }
        finally { vm.DisposeSignals(); }
        return Task.CompletedTask;
    });
}
