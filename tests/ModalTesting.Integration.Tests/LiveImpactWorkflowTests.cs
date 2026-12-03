using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    private static async Task<MainWindowViewModel> LiveImpactModel(LiveImpactHardwareFixture hardware)
    {
        var model = new MainWindowViewModel(hardware) { VoltageRate = "1024", LiveImpactLength = "1024", LiveImpactPreTrigger = "64" };
        await model.RefreshVoltageDevicesAsync();
        model.ApplySignalSetup(new(model.SignalCaptureSetup.Id, model.SignalCaptureSetup.Revision + 1,
            hardware.Data.Header.Configuration!.Setup.Channels.Select((c, i) => c with { InputChannel = $"fixture/ai{i}" }).ToArray()));
        model.SignalCaptureMode = 1; return model;
    }
    [Fact]
    public Task RealTimeCaptureAutomaticallyFinishesComputesAndRestoresWithoutOpeningHardware() => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new LiveImpactHardwareFixture(); var model = await LiveImpactModel(hardware);
        var restoreHardware = new LiveImpactHardwareFixture(); var reopened = new MainWindowViewModel(restoreHardware);
        try
        {
            var view = new SignalCaptureView { DataContext = model }; Layout(view);
            Assert.Equal(Visibility.Visible, ((FrameworkElement)view.FindName("LiveImpactPanel")).Visibility);
            Assert.True(model.CanStartSignalRecording, model.LiveImpactSetupError);
            var path = files.Path("live.mtsignal"); await model.StartSignalRecordingAsync(path);
            Assert.False(model.IsBusy); Assert.False(model.HasError, model.ErrorMessage); Assert.Equal(1, hardware.OpenCalls); Assert.Equal(1, hardware.DisposeCalls);
            Assert.Equal(4, model.SelectedTab); Assert.Equal("测试完成 · H1 已计算", model.SignalCaptureState);
            var editor = Assert.IsType<SignalTransferEditorModel>(model.FrequencyTransferEditor);
            Assert.True(editor.HasResults, editor.Message); Assert.True(editor.IsImpact); Assert.Equal(3, editor.ImpactReview!.AcceptedCount);
            Assert.Equal(2, editor.Results.Count); Assert.Equal(2, editor.TabIndex); Assert.Equal(1024, editor.Options.SegmentLength);
            Assert.Equal(1024.125 / 1024, editor.Results[0].Bins[1].FrequencyHz, 12);
            Assert.Single(model.ProjectSignalRecords); Assert.Equal("3", model.LiveImpactTarget);
            using (var reader = await SignalFileReader.OpenAsync(path))
            {
                Assert.Equal(6024, reader.SampleCount); Assert.Equal(SignalCompletion.SourceEnded, reader.Footer.Completion);
                for (var channel = 0; channel < 3; channel++)
                    Assert.Equal(hardware.Data.Values[channel].Take(6024), await reader.ReadChannelAsync(channel, 0, 6024));
            }
            var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            Assert.True(await model.SaveProjectAsync(files.Path("live.mtproj")), model.ErrorMessage);
            Assert.True(await reopened.OpenProjectAsync(files.Path("live.mtproj")), reopened.ErrorMessage);
            Assert.Equal(0, restoreHardware.OpenCalls); Assert.True(reopened.IsLiveImpactMode);
            Assert.Equal("1024", reopened.LiveImpactLength); Assert.Equal("64", reopened.LiveImpactPreTrigger);
            Assert.True(reopened.FrequencyTransferEditor!.HasResults); Assert.Equal(3, reopened.FrequencyTransferEditor.ImpactReview!.AcceptedCount);
            var legacy = JsonNode.Parse(await File.ReadAllTextAsync(files.Path("live.mtproj")))!;
            legacy["version"] = 31; legacy["workbench"]!.AsObject().Remove("liveImpact");
            legacy["workbench"]!.AsObject().Remove("singleAnalysis"); legacy["workbench"]!.AsObject().Remove("commonMethod");
            await File.WriteAllTextAsync(files.Path("legacy.mtproj"), legacy.ToJsonString());
            Assert.True(await reopened.OpenProjectAsync(files.Path("legacy.mtproj")), reopened.ErrorMessage);
            Assert.True(reopened.ProjectRequiresSaveAs); Assert.False(reopened.IsLiveImpactMode); Assert.Equal(0, restoreHardware.OpenCalls);
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path))); view.DataContext = null;
        }
        finally { model.DisposeSignals(); reopened.DisposeSignals(); }
    });
    [Fact]
    public Task UndoDuringCapturePreservesRawAndReplacesTheWithdrawnImpact() => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new LiveImpactHardwareFixture { PauseAfterFirst = true }; var model = await LiveImpactModel(hardware);
        var task = model.StartSignalRecordingAsync(files.Path("undo.mtsignal"));
        try
        {
            await hardware.Paused.Task.WaitAsync(TimeSpan.FromSeconds(5)); await WaitForCapture(() => model.UndoLiveImpactCommand.CanExecute(null));
            model.UndoLiveImpactCommand.Execute(null); hardware.Continue.TrySetResult(); await task;
            Assert.False(model.HasError, model.ErrorMessage); var editor = model.FrequencyTransferEditor!;
            Assert.True(editor.HasResults); Assert.Equal(4, editor.ImpactReview!.Candidates.Count); Assert.Equal(3, editor.ImpactReview.AcceptedCount);
            Assert.Contains("人工撤销", editor.ImpactReview.Candidates[0].Reason);
        }
        finally { hardware.Continue.TrySetResult(); model.StopSignalOperation(); await task; model.DisposeSignals(); }
    });
    [Fact]
    public Task ManualStopPreservesReviewWithoutClaimingTargetOrComputingH1() => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new LiveImpactHardwareFixture { PauseAfterFirst = true }; var model = await LiveImpactModel(hardware);
        var task = model.StartSignalRecordingAsync(files.Path("stop.mtsignal"));
        try
        {
            await hardware.Paused.Task.WaitAsync(TimeSpan.FromSeconds(5)); await WaitForCapture(() => model.UndoLiveImpactCommand.CanExecute(null));
            model.StopSignalOperation(); await task;
            Assert.False(model.HasError, model.ErrorMessage); Assert.False(model.FrequencyTransferEditor!.HasResults);
            Assert.Equal(1, model.FrequencyTransferEditor.ImpactReview!.AcceptedCount); Assert.Contains("提前结束", model.SignalStatus);
            Assert.True(await model.SaveProjectAsync(files.Path("partial.mtproj")), model.ErrorMessage);
        }
        finally { hardware.Continue.TrySetResult(); model.StopSignalOperation(); await task; model.DisposeSignals(); }
    });
    [Fact]
    public Task CleanupFailureCannotPublishSuccessfulAutomaticH1() => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new LiveImpactHardwareFixture { FailCleanup = true }; var model = await LiveImpactModel(hardware);
        try
        {
            await model.StartSignalRecordingAsync(files.Path("fault.mtsignal"));
            Assert.Contains("cleanup failure", model.ErrorMessage); Assert.Equal(1, hardware.DisposeCalls);
            Assert.False(model.FrequencyTransferEditor!.HasResults); Assert.Contains("中断", model.SignalCaptureState);
            using var reader = await SignalFileReader.OpenAsync(model.SignalFilePath); Assert.Equal(SignalCompletion.Interrupted, reader.Footer.Completion);
        }
        finally { model.DisposeSignals(); }
    });
    [Fact]
    public Task ShortRecordPreservesRawWithoutInventingCompletedImpacts() => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new LiveImpactHardwareFixture(); var model = await LiveImpactModel(hardware);
        try
        {
            model.LiveImpactLength = "32768";
            await model.StartSignalRecordingAsync(files.Path("short.mtsignal"));
            Assert.False(model.HasError, model.ErrorMessage); Assert.Null(model.FrequencyTransferEditor);
            Assert.Contains("尚无完整", model.SignalStatus); Assert.Equal("合格 0 / 3 次", model.LiveImpactCount);
            Assert.Single(model.ProjectSignalRecords); Assert.Equal(1, hardware.DisposeCalls);
        }
        finally { model.DisposeSignals(); }
    });
    [Fact]
    public Task MissingCalibrationBlocksStartAndContinuousRecordingStaysAvailable() => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new LiveImpactHardwareFixture(); var model = new MainWindowViewModel(hardware);
        try
        {
            await model.RefreshVoltageDevicesAsync(); model.SignalCaptureMode = 1;
            Assert.False(model.CanStartSignalRecording); Assert.Contains("已标定", model.LiveImpactSetupError);
            await model.StartSignalRecordingAsync(files.Path("invalid.mtsignal")); Assert.Equal(0, hardware.OpenCalls); Assert.False(File.Exists(files.Path("invalid.mtsignal")));
            model.SignalCaptureMode = 0; Assert.True(model.CanStartSignalRecording);
        }
        finally { model.DisposeSignals(); }
    });
}
