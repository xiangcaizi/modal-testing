using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
namespace ModalTesting.Integration.Tests;
public sealed partial class SignalWorkflowTests
{
    private static void ApplyCatalog(MainWindowViewModel model, SignalSetupEditorModel editor) => Assert.True(model.ApplySignalSetup(editor.Snapshot(), editor.SnapshotCatalog()));
    [Fact] public Task SensorCanMoveAcrossInputsSurviveChannelRemovalAndReopen() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware()) { UseSignalDemo = true };
        var reopened = new MainWindowViewModel(new NoHardware()) { UseSignalDemo = true };
        try
        {
            var original = ConfigureSensors(model); var force = original.Channels[0].Sensor!; var response = original.Channels[1].Sensor!;
            var editor = model.CreateSignalSetupEditor(); editor.SelectedChannel = editor.Channels[1]; editor.SelectedComponentId = force.ComponentId;
            Assert.Throws<ArgumentException>(() => editor.BindSelectedSensor()); editor.BindSelectedSensor(true);
            Assert.False(editor.Channels[0].Calibration.UsesSensitivity); Assert.Equal(force.SensorId, editor.Channels[1].SensorId);
            ApplyCatalog(model, editor); Assert.Contains(response, model.SignalSensors.Components);
            editor = model.CreateSignalSetupEditor(); editor.SelectedChannel = editor.Channels[1]; editor.RemoveChannel(); ApplyCatalog(model, editor);
            Assert.Single(model.SignalCaptureSetup.Channels); Assert.Equal(2, model.SignalSensors.Components.Count);
            Assert.True(await model.SaveProjectAsync(files.Path("catalog.mtproj")), model.ErrorMessage);
            Assert.True(await reopened.OpenProjectAsync(files.Path("catalog.mtproj")), reopened.ErrorMessage);
            Assert.Equal(model.SignalSensors.Components, reopened.SignalSensors.Components);
            editor = reopened.CreateSignalSetupEditor(); editor.AddChannel(); editor.SelectedComponentId = force.ComponentId; editor.BindSelectedSensor(); ApplyCatalog(reopened, editor);
            Assert.Equal(force, reopened.SignalCaptureSetup.Channels[1].Sensor);
        }
        finally { model.DisposeSignals(); reopened.DisposeSignals(); }
    });
    [Fact] public Task ThreeAxesShareIdentityAndKeepSeparateCalibrations() => OnDispatcher(() =>
    {
        var model = new MainWindowViewModel(new NoHardware()) { UseSignalDemo = true };
        try
        {
            var original = ConfigureSensors(model); var sensor = original.Channels[1].Sensor!;
            var editor = model.CreateSignalSetupEditor(); editor.Channels[1].Component = "X";
            foreach(var axis in new[] { "Y", "Z" })
            {
                editor.AddChannel(); editor.SelectedComponentId = sensor.ComponentId; editor.AddSensorComponent();
                Assert.True(editor.SelectedChannel.Calibration.HasErrors);
                editor.SelectedChannel.Component = axis; editor.SelectedChannel.Calibration.SensitivityText = axis == "Y" ? "110" : "120";
            }
            editor.Channels[2].SensorName = "三轴计"; ApplyCatalog(model, editor);
            var axes = model.SignalSensors.Components.Where(c => c.SensorId == sensor.SensorId).ToArray();
            Assert.Equal(3, axes.Length); Assert.Equal(3, axes.Select(c => c.ComponentId).Distinct().Count());
            Assert.All(axes, c => { Assert.Equal("三轴计", c.Name); Assert.Equal(1, c.CalibrationRevision); });
            Assert.Equal(new double[] { 100, 110, 120 }, axes.Select(c => c.Calibration.Sensitivity));
            editor = model.CreateSignalSetupEditor(); editor.Channels[2].Calibration.SensitivityText = "111"; ApplyCatalog(model, editor);
            Assert.Equal(2, model.SignalCaptureSetup.Channels[2].Sensor!.CalibrationRevision);
            Assert.Equal(1, model.SignalCaptureSetup.Channels[1].Sensor!.CalibrationRevision);
            Assert.Equal(1, original.Channels[1].Sensor!.CalibrationRevision);
        }
        finally { model.DisposeSignals(); }
        return Task.CompletedTask;
    });
    [Fact] public Task InvalidInputSelectsTheProblemChannelAndTableTracksBindings() => OnDispatcher(async () =>
    {
        var model = new MainWindowViewModel(new NoHardware()) { UseSignalDemo = true }; var editor = model.CreateSignalSetupEditor();
        var window = new SignalSetupWindow(editor);
        try
        {
            var root = (FrameworkElement)window.Content; Layout(root);
            editor.Channels[1].Name = ""; Assert.True(editor.Channels[1].HasErrors);
            Assert.Throws<ArgumentException>(() => editor.Snapshot()); Assert.Same(editor.Channels[1], editor.SelectedChannel);
            await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.Same(editor.SelectedChannel, ((DataGrid)window.FindName("ChannelGrid")).SelectedItem);
            editor.Channels[1].Name = "响应"; editor.Channels[1].PhysicalChannel = editor.Channels[0].PhysicalChannel;
            Assert.Contains("重复", editor.Channels[0].ErrorSummary); Assert.Throws<ArgumentException>(() => editor.Snapshot());
            editor.Channels[1].PhysicalChannel = "demo/1"; Assert.All(editor.Channels, c => Assert.False(c.HasErrors));
        }
        finally { window.DataContext = null; window.Close(); model.DisposeSignals(); }
    });
    [Fact] public Task DiscardedEditorCannotChangeProjectCatalogAndDetachKeepsIdentity() => OnDispatcher(() =>
    {
        var model = new MainWindowViewModel(new NoHardware()) { UseSignalDemo = true };
        try
        {
            var setup = ConfigureSensors(model); var saved = model.SignalSensors;
            var abandoned = model.CreateSignalSetupEditor(); abandoned.DetachSensor(); abandoned.Channels[1].SensorName = "未提交";
            Assert.Equal(setup.Channels, model.SignalCaptureSetup.Channels); Assert.Same(saved, model.SignalSensors);
            var editor = model.CreateSignalSetupEditor(); editor.DetachSensor(); ApplyCatalog(model, editor);
            Assert.Null(model.SignalCaptureSetup.Channels[0].Sensor); Assert.Contains(setup.Channels[0].Sensor!, model.SignalSensors.Components);
            editor = model.CreateSignalSetupEditor(); editor.SelectedComponentId = setup.Channels[0].Sensor!.ComponentId; editor.BindSelectedSensor();
            editor.SelectedChannel.Component = "力轴"; ApplyCatalog(model, editor);
            Assert.Equal(setup.Channels[0].Sensor!.ComponentId, model.SignalCaptureSetup.Channels[0].Sensor!.ComponentId);
            Assert.Equal(1, model.SignalCaptureSetup.Channels[0].Sensor!.CalibrationRevision);
        }
        finally { model.DisposeSignals(); }
        return Task.CompletedTask;
    });
}
