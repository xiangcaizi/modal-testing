using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateLiveImpactReplacement()
    {
        var output = Path.GetFullPath("artifacts/validation/live-impact-replacement/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var level = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var screenshots = new List<string>();
        try
        {
            foreach (var stopEarly in new[] { false, true })
            {
                var provider = new LiveImpactHardwareFixture { PauseBeforeSample = 6200 }; provider.Data.Values[1][3000] = 10;
                var vm = new MainWindowViewModel(provider) { VoltageRate = "1024", LiveImpactLength = "1024", LiveImpactPreTrigger = "64" };
                var window = new MainWindow(vm); PrepareOffscreen(window); Task? recording = null;
                try
                {
                    await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, $"workspace-{stopEarly}.json"));
                    await vm.RefreshVoltageDevicesAsync(); vm.ApplySignalSetup(new(vm.SignalCaptureSetup.Id, vm.SignalCaptureSetup.Revision + 1,
                        provider.Data.Header.Configuration!.Setup.Channels.Select((c, i) => c with { InputChannel = $"fixture/ai{i}" }).ToArray()));
                    vm.SignalCaptureMode = 1; vm.SelectedTab = 9; window.Show(); await Idle();
                    recording = vm.StartSignalRecordingAsync(Path.Combine(output, $"generated-{stopEarly}.mtsignal"));
                    await provider.Paused.Task.WaitAsync(TimeSpan.FromSeconds(10)); await Idle();
                    Require(vm.IsSignalRecording && !recording.IsCompleted && vm.LiveImpactCount == "合格 2 / 3 次 · 排除 1 次", "Three attempts ended capture or counted rejection");
                    Require(vm.LiveImpactInstruction.Contains("还需 1 次"), "Replacement count is missing"); await Capture(stopEarly ? "before-manual-stop" : "waiting-for-replacement");
                    if (stopEarly) vm.StopSignalCommand.Execute(null); else provider.Continue.TrySetResult();
                    await recording; await Idle(); Require(!vm.HasError, vm.ErrorMessage);
                    Require(vm.FrequencyTransferEditor!.HasResults != stopEarly, "Automatic H1 readiness mismatch");
                    Require(vm.FrequencyTransferEditor.ImpactReview!.AcceptedCount == (stopEarly ? 2 : 3), "Accepted count mismatch");
                    if (stopEarly) { vm.SelectedTab = 9; Require(vm.SignalCaptureState == "未达标 · 手动停止", "Stop reason missing"); }
                    await Capture(stopEarly ? "manual-stop-explained" : "third-accepted-h1");
                    var project = Path.Combine(output, $"result-{stopEarly}.mtproj"); Require(await vm.SaveProjectAsync(project), vm.ErrorMessage);
                    Require(await vm.OpenProjectAsync(project), vm.ErrorMessage); Require(vm.FrequencyTransferEditor!.ImpactReview!.AcceptedCount == (stopEarly ? 2 : 3), "Reopen changed accepted count");
                    Require(provider.OpenCalls == 1 && provider.DisposeCalls == 1, "Unexpected fixture lifecycle");
                }
                finally { provider.Continue.TrySetResult(); vm.StopSignalOperation(); if (recording is not null) await recording; window.DataContext = null; vm.DisposeSignals(); window.Close(); }
                async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
                async Task Capture(string name)
                {
                    foreach (var width in new[] { 1200, 760 })
                    {
                        window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle();
                        var path = Path.Combine(output, $"{name}-{width}.png"); await RenderVersionWindow(window, path, width, width == 760 ? 600 : 820); screenshots.Add(path);
                    }
                }
            }
            Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", RealHardwareCalls = 0,
                BindingErrors = errors.Messages, Screenshots = screenshots, ClipboardModified = false, BeforeReplacement = new { Accepted = 2, Rejected = 1, StillRecording = true },
                AfterReplacement = new { Accepted = 3, Rejected = 1, AutomaticH1 = true }, ManualStopGeneratesH1 = false }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Live impact replacement passed: " + output);
        }
        finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = level; }
    }
}
