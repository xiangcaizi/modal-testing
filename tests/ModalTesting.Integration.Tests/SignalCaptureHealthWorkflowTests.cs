using System.IO;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task InsufficientSpacePreventsHardwareOpenAndLeavesExistingRecordUntouched() => OnDispatcher(async () =>
    {
        using var files = new Files(); var provider = new HardwareStub();
        var model = new MainWindowViewModel(provider, new CaptureSpaceProbe { Bytes = SignalStorageMonitor.ReserveBytes });
        try
        {
            await model.RefreshVoltageDevicesAsync(); var path = files.Path("low-space.mtsignal");
            await model.StartSignalRecordingAsync(path);
            Assert.Contains("可用空间不足", model.ErrorMessage); Assert.Null(provider.Stream); Assert.False(File.Exists(path));
            Assert.False(model.IsBusy); Assert.Equal("未开始", model.SignalCaptureState);
            var existing = await files.Record(); Assert.True(await model.OpenSignalAsync(existing));
            await model.StartSignalRecordingAsync(existing); Assert.Contains("已存在", model.ErrorMessage);
            Assert.Equal(existing, model.SignalFilePath); using var read = await SignalFileReader.OpenAsync(existing); Assert.Equal(8192, read.SampleCount);
        }
        finally { model.DisposeSignals(); }
    });

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public Task WarningThenLowOrUnknownSpaceStopsAutomaticallyAndReopensVerifiedData(bool probeFailure) => OnDispatcher(async () =>
    {
        using var files = new Files(); var probe = new CaptureSpaceProbe { Bytes = 500L * 1048576 };
        var model = new MainWindowViewModel(new NoHardware(), probe) { UseSignalDemo = true, VoltageRate = "4096" };
        var view = new SignalCaptureView { DataContext = model }; Layout(view);
        var task = model.StartSignalRecordingAsync(files.Path("controlled-stop.mtsignal"));
        try
        {
            await WaitForCapture(() => model.SignalLivePlot is not null);
            await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.True(model.SignalSpaceWarning); Assert.Contains("500.00 MiB", ((TextBlock)view.FindName("SpaceSummary")).Text);
            Assert.Contains("空间偏低", ((TextBlock)view.FindName("SpaceDetail")).Text);
            Assert.Equal("正在采集", ((TextBlock)view.FindName("CaptureState")).Text);
            if (probeFailure) probe.Fail = true; else probe.Bytes = SignalStorageMonitor.ReserveBytes;
            await task.WaitAsync(TimeSpan.FromSeconds(6)); await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.False(model.IsBusy); Assert.False(model.StopSignalCommand.CanExecute(null)); Assert.True(model.HasError);
            Assert.Contains("已中断", model.SignalCaptureState);
            using var reader = await SignalFileReader.OpenAsync(model.SignalFilePath);
            Assert.True(reader.SampleCount > 0); Assert.Equal(SignalCompletion.Interrupted, reader.Footer.Completion);
            Assert.Contains(probeFailure ? "无法继续监测" : "保留阈值", reader.Footer.Message);
            var line = (LineSeries)model.SignalLivePlot!.Series[0]; Assert.True(line.Points.Count > 0);
            Assert.Equal((reader.SampleCount - 1) / reader.Header.ActualRateHz, line.Points[^1].X, 10);
            Assert.Equal(10, model.SelectedTab); Assert.Equal(0, (await reader.ReadChannelAsync(0, 0, 1))[0] - .25, 10);
        }
        finally { model.StopSignalOperation(); await task; view.DataContext = null; model.DisposeSignals(); }
    });

    [Fact]
    public Task ManualStopShowsFinalizingImmediatelyAndFinishesWithSavedState() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware()) { UseSignalDemo = true, VoltageRate = "4096" };
        var task = model.StartSignalRecordingAsync(files.Path("manual.mtsignal"));
        try
        {
            await WaitForCapture(() => model.SignalLivePlot is not null);
            model.StopSignalCommand.Execute(null);
            Assert.Equal("正在结束保存", model.SignalCaptureState); Assert.False(model.StopSignalCommand.CanExecute(null));
            await task; Assert.Equal("已保存", model.SignalCaptureState); Assert.False(model.HasError, model.ErrorMessage);
            using var reader = await SignalFileReader.OpenAsync(model.SignalFilePath); Assert.Equal(SignalCompletion.Stopped, reader.Footer.Completion);
        }
        finally { model.StopSignalOperation(); await task; model.DisposeSignals(); }
    });

    private sealed class CaptureSpaceProbe : ISignalSpaceProbe
    {
        public long Bytes; public volatile bool Fail;
        public long AvailableBytes(string directory) => Fail ? throw new IOException("injected space probe failure") : Interlocked.Read(ref Bytes);
    }
    [Fact]
    public Task ProbeLostBeforeFirstSampleStillProducesAReadableInterruptedRecord() => OnDispatcher(async () =>
    {
        using var files = new Files();
        var model = new MainWindowViewModel(new NoHardware(), new LostAfterPreflightProbe()) { UseSignalDemo = true };
        try
        {
            var path = files.Path("no-samples.mtsignal"); await model.StartSignalRecordingAsync(path);
            Assert.False(model.IsBusy); Assert.True(model.HasSignalRecording); Assert.Contains("无法继续监测", model.ErrorMessage);
            using var reader = await SignalFileReader.OpenAsync(path);
            Assert.Equal(0, reader.SampleCount); Assert.Equal(SignalCompletion.Interrupted, reader.Footer.Completion);
        }
        finally { model.DisposeSignals(); }
    });
    [Fact]
    public Task StopDuringPreflightDoesNotOpenHardwareOrCreateTheTarget() => OnDispatcher(async () =>
    {
        using var files = new Files(); using var probe = new GatedSpaceProbe(); var provider = new HardwareStub();
        var model = new MainWindowViewModel(provider, probe); await model.RefreshVoltageDevicesAsync();
        var path = files.Path("cancel-preflight.mtsignal"); var task = model.StartSignalRecordingAsync(path);
        try
        {
            await probe.Ready.Task.WaitAsync(TimeSpan.FromSeconds(5)); model.StopSignalOperation(); probe.Release.Set(); await task;
            Assert.Equal("未开始", model.SignalCaptureState); Assert.False(File.Exists(path)); Assert.Null(provider.Stream); Assert.False(model.IsBusy);
        }
        finally { probe.Release.Set(); model.StopSignalOperation(); await task; model.DisposeSignals(); }
    });
    private sealed class LostAfterPreflightProbe : ISignalSpaceProbe
    {
        private int calls;
        public long AvailableBytes(string directory) => Interlocked.Increment(ref calls) == 1 ? 2L * 1024 * 1048576 : throw new IOException("probe lost");
    }
    private sealed class GatedSpaceProbe : ISignalSpaceProbe, IDisposable
    {
        public TaskCompletionSource Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ManualResetEventSlim Release { get; } = new();
        public long AvailableBytes(string directory)
        {
            Ready.TrySetResult(); if (!Release.Wait(TimeSpan.FromSeconds(5))) throw new IOException("test probe timed out");
            return 2L * 1024 * 1048576;
        }
        public void Dispose() => Release.Dispose();
    }
    private static async Task WaitForCapture(Func<bool> ready)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!ready()) await Task.Delay(20, timeout.Token);
    }
}
