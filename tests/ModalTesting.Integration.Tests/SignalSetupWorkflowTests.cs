using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task LegacyProjectSaveUsesANewFileAndKeepsTheOriginalBytes() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            var path = files.Path("legacy.mtproj"); Assert.True(await model.SaveProjectAsync(path));
            var json = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(path))!;
            json["version"] = 10; json.AsObject().Remove("signalSetup"); await File.WriteAllTextAsync(path, json.ToJsonString());
            var before = await File.ReadAllBytesAsync(path); Assert.True(await model.OpenProjectAsync(path));
            Assert.True(model.ProjectRequiresSaveAs); ConfigureSensors(model);
            Assert.False(await model.SaveProjectAsync(path)); Assert.Equal(before, await File.ReadAllBytesAsync(path));
            Assert.True(await model.SaveProjectAsync(files.Path("upgraded.mtproj"))); Assert.False(model.ProjectRequiresSaveAs);
            Assert.Equal(before, await File.ReadAllBytesAsync(path));
        }
        finally { model.DisposeSignals(); }
    });
    private static SignalSetup ConfigureSensors(MainWindowViewModel model)
    {
        var editor = model.CreateSignalSetupEditor(); var first = editor.Channels[0]; var second = editor.Channels[1];
        first.Name = "激励"; first.Point = "P1"; first.SensorName = "测试力锤";
        first.Calibration.SensorType = first.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Force);
        first.Calibration.SensitivityText = "10";
        second.Name = "响应"; second.Point = "P2"; second.SensorName = "测试加速度计";
        second.Calibration.SensorType = second.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Acceleration);
        second.Calibration.SensitivityText = "100"; second.Calibration.OutputUnit = SignalOutputUnit.G;
        var setup = editor.Snapshot(); Assert.True(model.ApplySignalSetup(setup)); return setup;
    }

    [Fact]
    public Task CaptureFreezesCalibrationAndFutureEditsCannotChangeHistoricalSamplesOrAnalysis() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware()) { UseSignalDemo = true, VoltageRate = "4096" };
        var fresh = new MainWindowViewModel(new NoHardware());
        try
        {
            var setup = ConfigureSensors(model); var path = files.Path("configured.mtsignal");
            var task = model.StartSignalRecordingAsync(path);
            Assert.False(model.ApplySignalSetup(setup));
            await Task.Delay(1500); model.StopSignalOperation(); await task;
            Assert.False(model.HasError, model.ErrorMessage); Assert.Equal(setup.Channels[0].Sensor!.Calibration, model.SignalCalibration!.Snapshot());
            var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            Assert.True(await fresh.OpenSignalAsync(path)); Assert.Contains("测试力锤", fresh.SignalRecordedChannelDetails);
            fresh.SignalSegmentLength = "4096"; await fresh.AnalyzeSignalAsync();
            Assert.Equal(100, fresh.SignalResult!.Spectrum[128].FftPeakAmplitude, 8);

            var edit = model.CreateSignalSetupEditor(); edit.Channels[0].Calibration.SensitivityText = "20";
            var changed = edit.Snapshot(); Assert.True(model.ApplySignalSetup(changed));
            Assert.Equal(setup.Channels[0].Sensor!.SensorId, changed.Channels[0].Sensor!.SensorId);
            Assert.Equal(2, changed.Channels[0].Sensor!.CalibrationRevision);
            Assert.Equal(10, model.SignalCalibration!.Snapshot().Sensitivity);
            model.SignalCalibration.SensitivityText = "25";
            model.SelectedSignalChannel = 1; model.SignalCalibration!.SensitivityText = "200";
            model.SelectedSignalChannel = 0; Assert.Contains("后处理换算", model.SignalCalibrationOrigin);
            model.UseRecordedSignalCalibration(); Assert.Equal(10, model.SignalCalibration!.Snapshot().Sensitivity);
            model.SelectedSignalChannel = 1; Assert.Equal(200, model.SignalCalibration!.Snapshot().Sensitivity);
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));

            var next = files.Path("next.mtsignal"); var nextTask = model.StartSignalRecordingAsync(next);
            await Task.Delay(400); model.StopSignalOperation(); await nextTask;
            Assert.False(model.HasError, model.ErrorMessage);
            using var reader = await SignalFileReader.OpenAsync(next);
            Assert.Equal(20, reader.Header.RecordedCalibration(0).Sensitivity);
            Assert.Equal(changed.Revision, reader.Header.Configuration!.Setup.Revision);
            using var old = await SignalFileReader.OpenAsync(path); Assert.Equal(10, old.Header.RecordedCalibration(0).Sensitivity);

            var project = files.Path("setup.mtproj"); Assert.True(await model.SaveProjectAsync(project));
            Assert.True(await fresh.OpenProjectAsync(project)); Assert.Equal(changed.Id, fresh.SignalCaptureSetup.Id);
            Assert.Equal(changed.Channels, fresh.SignalCaptureSetup.Channels);
        }
        finally { model.StopSignalOperation(); model.DisposeSignals(); fresh.DisposeSignals(); }
    });

    [Fact]
    public Task EditorBindingsAreIsolatedAndReplacingASensorChangesIdentityOnlyWhenApplied() => OnDispatcher(async () =>
    {
        var model = new MainWindowViewModel(new NoHardware()); var setup = ConfigureSensors(model);
        var editor = model.CreateSignalSetupEditor(); var window = new SignalSetupWindow(editor); var root = (FrameworkElement)window.Content;
        try
        {
            Layout(root); var name = (TextBox)window.FindName("ChannelName"); Assert.Equal("激励", name.Text);
            name.Text = "冲击点"; await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.Equal("冲击点", editor.Channels[0].Name); Assert.Equal("激励", model.SignalCaptureSetup.Channels[0].Name);
            var selector = (ComboBox)window.FindName("ChannelSelector"); selector.SelectedIndex = 1;
            await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.Equal("响应", name.Text);
            selector.SelectedIndex = 0; await Dispatcher.Yield(DispatcherPriority.DataBind);
            ((Button)window.FindName("ReplaceSensor")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Throws<ArgumentException>(() => editor.Snapshot()); Assert.Equal(setup.Channels, model.SignalCaptureSetup.Channels);
            editor.Channels[0].SensorName = "新力锤"; editor.Channels[0].Calibration.SensitivityText = "5";
            var result = editor.Snapshot(); Assert.NotEqual(setup.Channels[0].Sensor!.SensorId, result.Channels[0].Sensor!.SensorId);
            Assert.Equal(setup.Channels[0].Id, result.Channels[0].Id); Assert.Equal(1, result.Channels[0].Sensor!.CalibrationRevision);
            Assert.True(model.ApplySignalSetup(result));
            Assert.Throws<ArgumentException>(() => model.ApplySignalSetup(new(setup.Id, result.Revision, setup.Channels)));
        }
        finally { window.DataContext = null; window.Close(); model.DisposeSignals(); }
    });

    [Fact]
    public Task PerRecordingDraftOverridesCapturedDefaultAndExplicitRestorePersists() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware()) { UseSignalDemo = true, VoltageRate = "4096" };
        try
        {
            await model.InitializeSignalWorkspaceAsync(files.Path("workspace.json"));
            ConfigureSensors(model); var path = files.Path("draft.mtsignal"); var task = model.StartSignalRecordingAsync(path);
            await Task.Delay(400); model.StopSignalOperation(); await task;
            model.SignalCalibration!.SensitivityText = "25";
            Assert.True(await model.OpenSignalAsync(await files.Record()));
            Assert.Equal(SignalCalibration.Voltage, model.SignalCalibration!.Snapshot());
            Assert.True(await model.OpenSignalAsync(path)); Assert.Equal(25, model.SignalCalibration!.Snapshot().Sensitivity);
            model.UseRecordedSignalCalibration(); Assert.True(await model.OpenSignalAsync(path));
            Assert.Equal(10, model.SignalCalibration!.Snapshot().Sensitivity);
        }
        finally { model.StopSignalOperation(); await model.FlushSignalWorkspaceAsync(); model.DisposeSignals(); }
    });
}
