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
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateCaptureLifecycleFeedback()
    {
        var output = Path.GetFullPath("artifacts/validation/capture-lifecycle/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var previous = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var screenshots = new List<string>();
        try
        {
            foreach (var startup in new[] { true, false })
            {
                var provider = new LiveImpactHardwareFixture { PauseBeforeSample = startup ? 0 : 1200, ActualRateHz = 2048 };
                var vm = new MainWindowViewModel(provider) { VoltageRate = "1024", LiveImpactLength = "1024", LiveImpactPreTrigger = "64" };
                var window = new MainWindow(vm); PrepareOffscreen(window); Task? recording = null;
                try
                {
                    await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, $"workspace-{startup}.json"));
                    await vm.RefreshVoltageDevicesAsync(); vm.ApplySignalSetup(new(vm.SignalCaptureSetup.Id, vm.SignalCaptureSetup.Revision + 1,
                        provider.Data.Header.Configuration!.Setup.Channels.Select((c, i) => c with { InputChannel = $"fixture/ai{i}" }).ToArray()));
                    vm.SignalCaptureMode = 1; vm.SelectedTab = 9; window.Show(); await Idle();
                    var view = Descendants(window).OfType<SignalCaptureView>().Single();
                    if (!startup)
                    {
                        vm.LiveImpactThreshold = "1000000000"; await Idle();
                        Require(!vm.CanStartSignalRecording && ((Button)view.FindName("StartRecording")).ToolTip?.ToString()?.Contains("量程") == true, "Unreachable trigger is unexplained or allowed");
                        await Capture("unreachable-trigger", true); vm.LiveImpactThreshold = "10";
                    }
                    recording = vm.StartSignalRecordingAsync(Path.Combine(output, $"generated-{startup}.mtsignal"));
                    await provider.Paused.Task.WaitAsync(TimeSpan.FromSeconds(10)); await Idle();
                    if (startup)
                    {
                        Require(vm.IsSignalRecording && vm.LiveImpactInstruction.Contains("请勿敲击") && !vm.LiveImpactInstruction.Contains("点击开始"), "Startup invites another start or hit");
                        Require(vm.StatusText == vm.SignalStatus && !vm.StatusText.Contains("写入权限"), "Footer retains preflight status after opening the source");
                        await Capture("startup-waiting", false); vm.StopSignalOperation();
                        Require(vm.LiveImpactInstruction.Contains("正在保存"), "Stop feedback is stale"); await recording;
                    }
                    else
                    {
                        Require(vm.LiveImpactInstruction.Contains("0.4 秒") && vm.LiveImpactResolutions.Single(c => c.Samples == 1024).Label == "2 Hz · 0.5 秒", "Rate-dependent feedback is stale");
                        await Capture("actual-rate-capturing", true);
                        provider.Continue.TrySetResult(); await recording; await Idle(); Require(!vm.HasError, vm.ErrorMessage);
                        Require(vm.FrequencyTransferEditor!.HasResults && vm.FrequencyTransferEditor.Results[0].Bins[1].FrequencyHz == 2, "H1 does not use actual rate");
                        await Capture("completed-h1", false);
                        var project = Path.Combine(output, "generated.mtproj"); Require(await vm.SaveProjectAsync(project), vm.ErrorMessage);
                        Require(await vm.OpenProjectAsync(project), vm.ErrorMessage); vm.SelectedTab = 9; await Idle();
                        Require(vm.SignalLiveSummary == "已记录 0 点/通道 · 0.00 s · 文件 0.00 MiB" && vm.SignalLivePlot is null, "Reopen retained old live totals");
                        await Capture("reopened-capture-reset", false);
                        Require(vm.FrequencyTransferEditor!.HasResults && provider.OpenCalls == 1, "Reopen lost H1 or accessed the provider");
                    }
                    Require(provider.DisposeCalls == 1, "Fixture was not released exactly once");
                    async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
                    async Task Capture(string name, bool showSettings)
                    {
                        foreach (var width in new[] { 1200, 760 })
                        {
                            window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle();
                            if (vm.SelectedTab == 9 && showSettings && ((FrameworkElement)view.FindName("SettingsPane")).Visibility != Visibility.Visible)
                            { ((Button)view.FindName("ParametersToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle(); }
                            var instruction = (TextBlock)view.FindName("LiveImpactInstructionText");
                            if (vm.SelectedTab == 9) Require(instruction.ActualHeight > 0 && instruction.ActualWidth > 80, "Impact instruction is not laid out");
                            var path = Path.Combine(output, $"{name}-{width}.png"); await RenderVersionWindow(window, path, width, width == 760 ? 600 : 820); screenshots.Add(path);
                        }
                    }
                }
                finally { provider.Continue.TrySetResult(); vm.StopSignalOperation(); if (recording is not null) await recording; window.DataContext = null; vm.DisposeSignals(); window.Close(); }
            }
            Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", RealHardwareCalls = 0,
                BindingErrors = errors.Messages, Screenshots = screenshots, SystemClipboardModified = false, RequestedRateHz = 1024,
                ActualRateHz = 2048, FrequencyStepHz = 2, ProjectReopened = true, ReopenRetainedLiveTotals = false }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Capture lifecycle passed: " + output);
        }
        finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previous; }
    }
}
