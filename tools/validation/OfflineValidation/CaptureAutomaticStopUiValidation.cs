using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private sealed class AutomaticStopSpaceProbe : ISignalSpaceProbe
    {
        public volatile bool Stop, Unavailable;
        public long AvailableBytes(string directory) => Unavailable ? throw new IOException("离线测试：容量查询不可用")
            : Stop ? SignalStorageMonitor.ReserveBytes : 2L * 1024 * 1048576;
    }

    private static async Task ValidateCaptureAutomaticStop()
    {
        var output = Path.GetFullPath("artifacts/validation/capture-automatic-stop/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var previous = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var screenshots = new List<string>();
        try
        {
            foreach (var unavailable in new[] { false, true })
            {
                var probe = new AutomaticStopSpaceProbe();
                var provider = new LiveImpactHardwareFixture { PauseAfterFirst = true, PauseOnDispose = true, BlockDelayMilliseconds = 10 };
                var vm = new MainWindowViewModel(provider, probe) { VoltageRate = "1024", LiveImpactLength = "1024", LiveImpactPreTrigger = "64" };
                var window = new MainWindow(vm); PrepareOffscreen(window); Task? recording = null;
                try
                {
                    await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, $"workspace-{unavailable}.json"));
                    await vm.RefreshVoltageDevicesAsync(); vm.ApplySignalSetup(new(vm.SignalCaptureSetup.Id, vm.SignalCaptureSetup.Revision + 1,
                        provider.Data.Header.Configuration!.Setup.Channels.Select((c, i) => c with { InputChannel = $"fixture/ai{i}" }).ToArray()));
                    vm.SignalCaptureMode = 1; vm.SelectedTab = 9; window.Show(); await Idle();
                    var view = Descendants(window).OfType<SignalCaptureView>().Single();
                    recording = vm.StartSignalRecordingAsync(Path.Combine(output, $"generated-{unavailable}.mtsignal"));
                    await provider.Paused.Task.WaitAsync(TimeSpan.FromSeconds(10)); await Idle();
                    Require(((Button)view.FindName("UndoLiveImpact")).IsEnabled, "No accepted hit before automatic stop");
                    if (unavailable) probe.Unavailable = true; else probe.Stop = true;
                    await Task.Delay(1100); provider.Continue.TrySetResult();
                    await provider.Disposing.Task.WaitAsync(TimeSpan.FromSeconds(10)); await Idle();
                    Require(!recording.IsCompleted && vm.SignalCaptureState == "正在结束保存", "Did not observe automatic finalization");
                    Require(((TextBlock)view.FindName("LiveImpactInstructionText")).Text.Contains("正在保存"), "Instruction still invites hitting");
                    Require(!((Button)view.FindName("UndoLiveImpact")).IsEnabled && !((Button)view.FindName("StopRecording")).IsEnabled, "Stale action remains enabled");
                    await Capture("finalizing");
                    provider.ContinueDispose.TrySetResult(); await recording; await Idle();
                    Require(vm.HasError && vm.FrequencyTransferEditor is { HasResults: false, ImpactReview.AcceptedCount: 1 }, "Incomplete record incorrectly computed H1 or lost review");
                    vm.SelectedTab = 9; await Idle(); await Capture("saved-interrupted");
                    probe.Stop = false; probe.Unavailable = false;
                    var project = Path.Combine(output, $"generated-{unavailable}.mtproj"); Require(await vm.SaveProjectAsync(project), vm.ErrorMessage);
                    Require(await vm.OpenProjectAsync(project), vm.ErrorMessage);
                    Require(vm.FrequencyTransferEditor is { HasResults: false, ImpactReview.AcceptedCount: 1 }, "Reopen changed incomplete review");
                    Require(provider.OpenCalls == 1 && provider.DisposeCalls == 1, "Unexpected fixture lifecycle");
                    async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
                    async Task Capture(string state)
                    {
                        foreach (var width in new[] { 1200, 760 })
                        {
                            var path = Path.Combine(output, $"{(unavailable ? "unavailable" : "low-space")}-{state}-{width}.png");
                            await RenderVersionWindow(window, path, width, width == 760 ? 600 : 820); screenshots.Add(path);
                            Require(((FrameworkElement)view.FindName("LivePlot")).ActualHeight >= 160, "Capture preview compressed below readable height");
                            var scroll = (ScrollViewer)view.FindName("CaptureContentScroll");
                            if (scroll.ScrollableHeight > 0)
                            {
                                scroll.ScrollToEnd(); await Idle();
                                Require(scroll.VerticalOffset >= scroll.ScrollableHeight - 1, "Cannot reach the full preview");
                                var previewPath = Path.Combine(output, $"{(unavailable ? "unavailable" : "low-space")}-{state}-{width}-preview.png");
                                await RenderVersionWindow(window, previewPath, width, width == 760 ? 600 : 820); screenshots.Add(previewPath);
                                scroll.ScrollToTop(); await Idle();
                            }
                        }
                    }
                }
                finally
                {
                    provider.Continue.TrySetResult(); provider.ContinueDispose.TrySetResult(); vm.StopSignalOperation();
                    if (recording is not null) await recording; window.DataContext = null; vm.DisposeSignals(); window.Close();
                }
            }
            Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", RealHardwareCalls = 0,
                BindingErrors = errors.Messages, Screenshots = screenshots, SystemClipboardModified = false, PartialReviewReopened = true,
                AutomaticH1ForIncompleteTest = false }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Capture automatic stop passed: " + output);
        }
        finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previous; }
    }
}
