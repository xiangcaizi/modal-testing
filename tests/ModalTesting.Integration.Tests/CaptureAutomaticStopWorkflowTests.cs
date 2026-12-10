using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory] [InlineData(760, 400)] [InlineData(1200, 650)]
    public Task CapturePreviewRemainsReadableAndReachableInLimitedPageSpace(int width, int height) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = await LiveImpactModel(new LiveImpactHardwareFixture());
        var view = new SignalCaptureView { DataContext = vm };
        var window = new Window { Content = view, Width = width, Height = height, Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false };
        try
        {
            await vm.StartSignalRecordingAsync(files.Path("preview.mtsignal"));
            window.Show(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            Assert.True(((FrameworkElement)view.FindName("LivePlot")).ActualHeight >= 160);
            var scroll = (ScrollViewer)view.FindName("CaptureContentScroll");
            if (height == 400) Assert.True(scroll.ScrollableHeight > 0);
            scroll.ScrollToEnd(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            Assert.InRange(scroll.VerticalOffset, scroll.ScrollableHeight - 1, scroll.ScrollableHeight + 1);
            Assert.Equal(Visibility.Visible, ((FrameworkElement)view.FindName("StartRecording")).Visibility);
            var recent = (Border)view.FindName("RecentRecordsPane"); recent.Visibility = Visibility.Visible;
            ((Expander)recent.Child).IsExpanded = true;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            Assert.True(((FrameworkElement)view.FindName("LivePlot")).ActualHeight >= 180);
            scroll.ScrollToEnd(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            Assert.InRange(scroll.VerticalOffset, scroll.ScrollableHeight - 1, scroll.ScrollableHeight + 1);
            Assert.True(vm.FrequencyTransferEditor!.HasResults);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
    });

    [Theory] [InlineData(false)] [InlineData(true)]
    public Task AutomaticImpactStopUpdatesBoundInstructionAndUndoBeforeCleanupCompletes(bool unavailable) => OnDispatcher(async () =>
    {
        using var files = new Files(); var probe = new CaptureSpaceProbe { Bytes = 2L * 1024 * 1048576 };
        var provider = new LiveImpactHardwareFixture { PauseAfterFirst = true, PauseOnDispose = true, BlockDelayMilliseconds = 10 };
        var vm = new MainWindowViewModel(provider, probe) { VoltageRate = "1024", LiveImpactLength = "1024", LiveImpactPreTrigger = "64" };
        await vm.RefreshVoltageDevicesAsync();
        vm.ApplySignalSetup(new(vm.SignalCaptureSetup.Id, vm.SignalCaptureSetup.Revision + 1,
            provider.Data.Header.Configuration!.Setup.Channels.Select((c, i) => c with { InputChannel = $"fixture/ai{i}" }).ToArray()));
        vm.SignalCaptureMode = 1;
        var view = new SignalCaptureView { DataContext = vm }; Layout(view);
        var path = files.Path("automatic-stop.mtsignal"); var recording = vm.StartSignalRecordingAsync(path);
        try
        {
            await provider.Paused.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await WaitForCapture(() => ((Button)view.FindName("UndoLiveImpact")).IsEnabled);
            Assert.Contains("可继续敲击", ((TextBlock)view.FindName("LiveImpactInstructionText")).Text);
            // Let the recorder's one-second storage check become due while the source is held after one accepted hit.
            if (unavailable) probe.Fail = true; else probe.Bytes = SignalStorageMonitor.ReserveBytes;
            await Task.Delay(1100); provider.Continue.TrySetResult();
            await provider.Disposing.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await WaitForCapture(() => vm.SignalCaptureState == "正在结束保存");
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); view.UpdateLayout();
            Assert.True(vm.IsSignalRecording); Assert.False(recording.IsCompleted);
            Assert.Contains("正在保存", ((TextBlock)view.FindName("LiveImpactInstructionText")).Text);
            Assert.False(((Button)view.FindName("UndoLiveImpact")).IsEnabled);
            Assert.False(((Button)view.FindName("StopRecording")).IsEnabled);
            Assert.Equal(vm.SignalStatus, vm.StatusText);
            Assert.Contains(unavailable ? "无法继续监测" : "保留阈值", vm.SignalStatus);
            provider.ContinueDispose.TrySetResult(); await recording;
            Assert.False(vm.IsBusy); Assert.True(vm.HasError); Assert.False(vm.FrequencyTransferEditor!.HasResults);
            Assert.Equal(1, vm.FrequencyTransferEditor.ImpactReview!.AcceptedCount);
            using var reader = await SignalFileReader.OpenAsync(path);
            Assert.Equal(SignalCompletion.Interrupted, reader.Footer.Completion); Assert.True(reader.SampleCount > 0);
            Assert.Equal(1, provider.OpenCalls); Assert.Equal(1, provider.DisposeCalls);
        }
        finally
        {
            provider.Continue.TrySetResult(); provider.ContinueDispose.TrySetResult(); vm.StopSignalOperation();
            await recording; view.DataContext = null; vm.DisposeSignals();
        }
    });
}
