using ModalTesting.Core.Signals;
using ModalTesting.Core.Acquisition;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData("overload", SignalImpactFlags.Overload)]
    [InlineData("tail", SignalImpactFlags.Tail)]
    [InlineData("pre", SignalImpactFlags.PreTrigger)]
    [InlineData("double", SignalImpactFlags.DoubleImpact)]
    public Task ThreeAttemptsWithOneRejectedRemainRecordingUntilThirdAcceptedHit(string failure, SignalImpactFlags flag) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new LiveImpactHardwareFixture { PauseBeforeSample = 6200 };
        if (failure == "overload") hardware.Data.Values[1][3000] = 10;
        if (failure == "tail") for (var i = 3858; i < 3960; i++) hardware.Data.Values[1][i] = 1;
        if (failure == "pre") for (var i = 2936; i < 3000; i++) hardware.Data.Values[1][i] = i % 2 == 0 ? 1 : -1;
        if (failure == "double") hardware.Data.Values[2][3050] = .6;
        var model = await LiveImpactModel(hardware);
        var task = model.StartSignalRecordingAsync(files.Path("replacement.mtsignal"));
        try
        {
            await hardware.Paused.Task.WaitAsync(TimeSpan.FromSeconds(8));
            await WaitForCapture(() => model.LiveImpactHistory.Count == 3);
            Assert.True(model.IsSignalRecording); Assert.False(task.IsCompleted);
            Assert.Contains("合格 2 / 3 次", model.LiveImpactCount);
            Assert.Contains("排除 1 次", model.LiveImpactCount); Assert.Contains("还需 1 次", model.LiveImpactInstruction);
            Assert.Contains("排除", model.LiveImpactHistory[1]); Assert.Equal("等待敲击", model.SignalCaptureState);
            hardware.Continue.TrySetResult(); await task;
            Assert.False(model.HasError, model.ErrorMessage); Assert.Equal("测试完成 · H1 已计算", model.SignalCaptureState);
            var editor = model.FrequencyTransferEditor!; Assert.True(editor.HasResults, editor.Message);
            var review = editor.ImpactReview!; Assert.Equal(4, review.Candidates.Count); Assert.Equal(3, review.AcceptedCount);
            Assert.True(review.Candidates[1].Flags.HasFlag(flag)); Assert.Equal(ImpactDecision.Rejected, review.Candidates[1].Decision);
            Assert.All(editor.Results, r => Assert.Equal(3, r.Source.Impacts!.AcceptedCount));
            using (var raw = await SignalFileReader.OpenAsync(model.SignalFilePath))
            { Assert.Equal(9024, raw.SampleCount); Assert.Equal(SignalCompletion.SourceEnded, raw.Footer.Completion); }
            Assert.True(await model.SaveProjectAsync(files.Path("replacement.mtproj")), model.ErrorMessage);
            Assert.True(await model.OpenProjectAsync(files.Path("replacement.mtproj")), model.ErrorMessage);
            Assert.Equal(3, model.FrequencyTransferEditor!.ImpactReview!.AcceptedCount);
            Assert.Equal(1, hardware.OpenCalls); Assert.Equal(1, hardware.DisposeCalls);
        }
        finally { hardware.Continue.TrySetResult(); model.StopSignalOperation(); await task; model.DisposeSignals(); }
    });

    [Fact]
    public Task ThreeRejectedAttemptsWaitForThreeMoreAcceptedHits() => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new LiveImpactHardwareFixture
        { Data = new(14000, [1000, 3000, 5000, 8000, 10000, 12000]), PauseBeforeSample = 6200 };
        foreach (var hit in new[] { 1000, 3000, 5000 }) hardware.Data.Values[1][hit] = 10;
        var vm = await LiveImpactModel(hardware); var task = vm.StartSignalRecordingAsync(files.Path("three-bad.mtsignal"));
        try
        {
            await hardware.Paused.Task.WaitAsync(TimeSpan.FromSeconds(8)); await WaitForCapture(() => vm.LiveImpactHistory.Count == 3);
            Assert.True(vm.IsSignalRecording); Assert.False(task.IsCompleted);
            Assert.Contains("合格 0 / 3 次", vm.LiveImpactCount); Assert.Contains("排除 3 次", vm.LiveImpactCount);
            Assert.Contains("还需 3 次", vm.LiveImpactInstruction); Assert.Contains("未计入合格次数", vm.LiveImpactLastResult);
            hardware.Continue.TrySetResult(); await task;
            Assert.False(vm.HasError, vm.ErrorMessage); Assert.True(vm.FrequencyTransferEditor!.HasResults);
            Assert.Equal(6, vm.FrequencyTransferEditor.ImpactReview!.Candidates.Count);
            Assert.Equal(3, vm.FrequencyTransferEditor.ImpactReview.AcceptedCount);
        }
        finally { hardware.Continue.TrySetResult(); vm.StopSignalOperation(); await task; vm.DisposeSignals(); }
    });

    [Theory] [InlineData(false)] [InlineData(true)]
    public Task BelowTargetStopExplainsWhyAndNeverPublishesAutomaticH1(bool manuallyStopped) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new LiveImpactHardwareFixture
        { Data = new(6200, [1000, 3000, 5000]), PauseBeforeSample = manuallyStopped ? 6100 : null };
        hardware.Data.Values[1][3000] = 10;
        var vm = await LiveImpactModel(hardware); var task = vm.StartSignalRecordingAsync(files.Path("short.mtsignal"));
        try
        {
            if (manuallyStopped)
            {
                await hardware.Paused.Task.WaitAsync(TimeSpan.FromSeconds(8)); await WaitForCapture(() => vm.LiveImpactHistory.Count == 3);
                vm.StopSignalOperation();
            }
            await task; Assert.False(vm.HasError, vm.ErrorMessage); Assert.False(vm.FrequencyTransferEditor!.HasResults);
            Assert.Equal(2, vm.FrequencyTransferEditor.ImpactReview!.AcceptedCount);
            Assert.Equal(manuallyStopped ? "未达标 · 手动停止" : "未达标 · 数据源提前结束", vm.SignalCaptureState);
            Assert.Contains("未自动计算 H1", vm.SignalStatus); Assert.Contains("合格次数未达标", vm.LiveImpactInstruction);
        }
        finally { hardware.Continue.TrySetResult(); vm.StopSignalOperation(); await task; vm.DisposeSignals(); }
    });
}
