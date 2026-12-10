using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task ImpactStartupAndStopNeverInviteAnotherStartOrHit() => OnDispatcher(async () =>
    {
        using var files = new Files(); var provider = new LiveImpactHardwareFixture { PauseBeforeSample = 0 };
        var vm = await LiveImpactModel(provider); var view = new SignalCaptureView { DataContext = vm }; Layout(view);
        var recording = vm.StartSignalRecordingAsync(files.Path("waiting.mtsignal"));
        try
        {
            await provider.Paused.Task.WaitAsync(TimeSpan.FromSeconds(5)); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.True(vm.IsSignalRecording); Assert.False(vm.CanStartSignalRecording);
            Assert.Equal(vm.SignalStatus, vm.StatusText); Assert.DoesNotContain("写入权限", vm.StatusText);
            Assert.Contains("请勿敲击", ((TextBlock)view.FindName("LiveImpactInstructionText")).Text);
            Assert.DoesNotContain("点击开始", vm.LiveImpactInstruction);
            vm.StopSignalOperation(); view.UpdateLayout();
            Assert.Contains("正在保存", ((TextBlock)view.FindName("LiveImpactInstructionText")).Text);
            await recording; Assert.False(vm.IsBusy); Assert.Equal(1, provider.DisposeCalls);
        }
        finally { provider.Continue.TrySetResult(); vm.StopSignalOperation(); await recording; view.DataContext = null; vm.DisposeSignals(); }
    });

    [Fact]
    public Task ImpactStopUpdatesInstructionBeforeTheSourceFinishes() => OnDispatcher(async () =>
    {
        using var files = new Files(); var provider = new LiveImpactHardwareFixture { PauseAfterFirst = true };
        var vm = await LiveImpactModel(provider); var view = new SignalCaptureView { DataContext = vm }; Layout(view);
        var recording = vm.StartSignalRecordingAsync(files.Path("stop-feedback.mtsignal"));
        try
        {
            await provider.Paused.Task.WaitAsync(TimeSpan.FromSeconds(5)); await WaitForCapture(() => vm.UndoLiveImpactCommand.CanExecute(null));
            vm.StopSignalOperation();
            // Observe the binding synchronously before the worker's cancelled operation can resume on this dispatcher.
            view.UpdateLayout();
            Assert.Contains("正在保存", ((TextBlock)view.FindName("LiveImpactInstructionText")).Text);
            Assert.False(vm.UndoLiveImpactCommand.CanExecute(null));
            await recording; Assert.False(vm.FrequencyTransferEditor!.HasResults);
        }
        finally { provider.Continue.TrySetResult(); vm.StopSignalOperation(); await recording; view.DataContext = null; vm.DisposeSignals(); }
    });

    [Theory] [InlineData(false)] [InlineData(true)]
    public Task UnreachableTriggerDisablesStartBeforeChoosingFileAndContinuousCaptureStillWorks(bool aboveLimit) => OnDispatcher(async () =>
    {
        using var files = new Files(); var provider = new LiveImpactHardwareFixture(); var vm = await LiveImpactModel(provider);
        var view = new SignalCaptureView { DataContext = vm }; Layout(view);
        try
        {
            var reference = vm.SignalCaptureSetup.Channels.Single(c => c.Role == ModalTesting.Core.Signals.SignalChannelRole.Reference);
            var limit = vm.SelectedVoltageDevice!.Capabilities.InputRangeVolts * reference.Sensor!.Calibration.ScalePerVolt();
            vm.LiveImpactThreshold = ((aboveLimit ? 2 : 1) * limit).ToString("G17", System.Globalization.CultureInfo.InvariantCulture);
            await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.False(vm.CanStartSignalRecording); Assert.Contains("量程", vm.LiveImpactSetupError);
            Assert.Contains("量程", ((Button)view.FindName("StartRecording")).ToolTip?.ToString());
            var path = files.Path("invalid.mtsignal"); await vm.StartSignalRecordingAsync(path);
            Assert.False(File.Exists(path)); Assert.Equal(0, provider.OpenCalls);
            vm.SignalCaptureMode = 0; Assert.True(vm.CanStartSignalRecording);
            vm.SignalCaptureMode = 1; vm.LiveImpactThreshold = "10";
            Assert.True(vm.CanStartSignalRecording); Assert.Empty(vm.LiveImpactSetupError);
        }
        finally { view.DataContext = null; vm.DisposeSignals(); }
    });

    [Theory] [InlineData(false)] [InlineData(true)]
    public Task DisabledCaptureExplainsRateOrImpactErrorWhenSettingsAreCollapsed(bool badRate) => OnDispatcher(async () =>
    {
        var provider = new LiveImpactHardwareFixture(); var vm = await LiveImpactModel(provider);
        var view = new SignalCaptureView { DataContext = vm }; Layout(view);
        try
        {
            ((FrameworkElement)view.FindName("SettingsPane")).Visibility = Visibility.Collapsed;
            if (badRate) vm.VoltageRate = "-"; else vm.LiveImpactTarget = "1";
            await Dispatcher.Yield(DispatcherPriority.DataBind);
            var button = (Button)view.FindName("StartRecording"); Assert.False(button.IsEnabled);
            var error = badRate ? vm.SignalCaptureRateError : vm.LiveImpactSetupError;
            Assert.NotEmpty(error); Assert.Equal(error, button.ToolTip);
            Assert.Equal(error, System.Windows.Automation.AutomationProperties.GetHelpText(button));
            Assert.True(ToolTipService.GetShowOnDisabled(button)); Assert.Equal(0, provider.OpenCalls);
        }
        finally { view.DataContext = null; vm.DisposeSignals(); }
    });

    [Fact]
    public Task ActualImpactRateDrivesResolutionTimingAndCountdownWithoutChangingDraft() => OnDispatcher(async () =>
    {
        using var files = new Files(); var provider = new LiveImpactHardwareFixture { PauseBeforeSample = 1200, ActualRateHz = 2048 };
        var vm = await LiveImpactModel(provider); var recording = vm.StartSignalRecordingAsync(files.Path("actual-rate.mtsignal"));
        try
        {
            await provider.Paused.Task.WaitAsync(TimeSpan.FromSeconds(5)); await WaitForCapture(() => vm.LiveImpactInstruction.Contains("还需约"));
            Assert.Equal("2 Hz · 0.5 秒", vm.LiveImpactResolutions.Single(c => c.Samples == 1024).Label);
            Assert.Contains("实际", vm.LiveImpactTiming); Assert.Contains("0.5 秒", vm.LiveImpactTiming);
            // Stream waits through trigger + segment length, including its post-window double-hit guard.
            Assert.Contains("0.4 秒", vm.LiveImpactInstruction);
            Assert.Equal("1024", vm.VoltageRate); Assert.Equal("1024", vm.LiveImpactLength);
            provider.Continue.TrySetResult(); await recording;
            Assert.False(vm.HasError, vm.ErrorMessage); Assert.True(vm.FrequencyTransferEditor!.HasResults);
            Assert.Equal(2, vm.FrequencyTransferEditor.Results[0].Bins[1].FrequencyHz);
            Assert.Contains("预计", vm.LiveImpactTiming);
            Assert.True(await vm.SaveProjectAsync(files.Path("actual-rate.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("actual-rate.mtproj")), vm.ErrorMessage);
            Assert.Equal("1024", vm.VoltageRate); Assert.Equal(2, vm.FrequencyTransferEditor!.Results[0].Bins[1].FrequencyHz);
            Assert.Equal(1, provider.OpenCalls);
        }
        finally { provider.Continue.TrySetResult(); vm.StopSignalOperation(); await recording; vm.DisposeSignals(); }
    });

    [Theory] [InlineData(false)] [InlineData(true)]
    public Task NewOrReopenedProjectDoesNotRetainPreviousLiveCaptureTotals(bool reopen) => OnDispatcher(async () =>
    {
        using var files = new Files(); var provider = new LiveImpactHardwareFixture(); var vm = await LiveImpactModel(provider);
        try
        {
            await vm.StartSignalRecordingAsync(files.Path("finished.mtsignal")); Assert.False(vm.HasError, vm.ErrorMessage);
            Assert.NotNull(vm.SignalLivePlot); Assert.DoesNotContain("已记录 0 点", vm.SignalLiveSummary);
            var project = files.Path("finished.mtproj"); Assert.True(await vm.SaveProjectAsync(project), vm.ErrorMessage);
            if (reopen) Assert.True(await vm.OpenProjectAsync(project), vm.ErrorMessage); else vm.NewProject();
            Assert.Null(vm.SignalLivePlot); Assert.Equal("待开始", vm.SignalCaptureState); Assert.False(vm.HasSignalCapturePath);
            Assert.Equal("已记录 0 点/通道 · 0.00 s · 文件 0.00 MiB", vm.SignalLiveSummary);
            Assert.Equal("开始前检查可用空间与写入权限。", vm.SignalSpaceSummary); Assert.False(vm.SignalSpaceWarning);
            Assert.Equal(1, provider.OpenCalls);
            if (reopen) Assert.True(vm.FrequencyTransferEditor!.HasResults);
        }
        finally { vm.DisposeSignals(); }
    });
}
