using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(1200, false)][InlineData(760, false)][InlineData(1200, true)][InlineData(760, true)]
    public Task CatalogTargetSelectionControlsActualBindingAndSurvivesReopen(int width, bool move) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = FixtureHardware.CreateModel(); var original = ConfigureSensors(vm);
        var force = original.Channels[0].Sensor!; var response = original.Channels[1].Sensor!;
        var edit = vm.CreateSignalSetupEditor();
        if (!move) edit.DetachSensor();
        edit.Channels[1].Coupling = InputCoupling.AC;
        var window = new SignalSetupWindow(edit) { Width = width, Height = width == 760 ? 600 : 820,
            Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        try
        {
            window.Show(); await Idle();
            var tabs = (TabControl)window.FindName("DetailTabs"); tabs.SelectedIndex = 1; await Idle();
            var target = (ComboBox)window.FindName("CatalogChannelSelector");
            var sensor = (ComboBox)window.FindName("SensorCatalogSelector"); sensor.SelectedValue = force.ComponentId; await Idle();
            var bind = (Button)window.FindName("BindCatalogSensor"); var transfer = (Button)window.FindName("MoveCatalogSensor");
            Assert.True(target.IsVisible); Assert.Same(edit.Channels[0], target.SelectedItem);
            Assert.Equal(!move, bind.IsEnabled); Assert.False(transfer.IsEnabled);
            target.SelectedItem = edit.Channels[1]; await Idle();
            Assert.Same(edit.Channels[1], edit.SelectedChannel);
            Assert.Same(edit.Channels[1], ((DataGrid)window.FindName("ChannelGrid")).SelectedItem);
            Assert.Equal(force.ComponentId, sensor.SelectedValue); Assert.Equal(move, transfer.IsEnabled);
            Assert.Equal(!move, bind.IsEnabled); Assert.Equal(1, tabs.SelectedIndex);
            tabs.SelectedIndex = 0; await Idle();
            var settingsTarget = (ComboBox)window.FindName("ChannelSelector"); Assert.Same(target.SelectedItem, settingsTarget.SelectedItem);
            settingsTarget.SelectedItem = edit.Channels[0]; await Idle(); tabs.SelectedIndex = 1; await Idle();
            Assert.Same(edit.Channels[0], target.SelectedItem); Assert.False(transfer.IsEnabled);
            target.SelectedItem = edit.Channels[1]; await Idle();
            (move ? transfer : bind).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle();
            var snapshot = edit.Snapshot(); Assert.Null(snapshot.Channels[0].Sensor); Assert.Equal(force, snapshot.Channels[1].Sensor);
            Assert.Equal(original.Channels[0].Input, snapshot.Channels[0].Input);
            Assert.Equal(InputCoupling.AC, snapshot.Channels[1].Input!.Coupling);
            Assert.Contains(response, edit.SnapshotCatalog().Components); Assert.Equal(0, tabs.SelectedIndex);
            Assert.Equal(original.Channels, vm.SignalCaptureSetup.Channels); Assert.Null(window.Result);
            ApplyCatalog(vm, edit); Assert.True(await vm.SaveProjectAsync(files.Path("target.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("target.mtproj")), vm.ErrorMessage);
            Assert.Equal(snapshot.Channels, vm.SignalCaptureSetup.Channels); Assert.Contains(response, vm.SignalSensors.Components);
        }
        finally { window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });
}
