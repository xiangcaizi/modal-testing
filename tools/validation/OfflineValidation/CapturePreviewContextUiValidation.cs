using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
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
    private static async Task ValidateCapturePreviewContext()
    {
        var output = Path.GetFullPath("artifacts/validation/capture-preview-context/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var previous = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var screenshots = new List<string>(); var opens = 0;
        try
        {
            foreach (var stage in new[] { "preflight", "empty", "recorded" })
            {
                var provider = new DeviceCapabilityFixture(); var probe = new CapturePreviewSpaceProbe { FailBeforeOpen = stage == "preflight", FailAfterPreflight = stage == "empty" };
                var vm = new MainWindowViewModel(provider, probe); var window = new MainWindow(vm); PrepareOffscreen(window);
                try
                {
                    await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, stage + "-workspace.json")); await vm.RefreshVoltageDevicesAsync();
                    var edit = vm.CreateSignalSetupEditor(); while (edit.Channels.Count < 4) edit.AddChannel();
                    for (var i = 0; i < 4; i++) edit.Channels[i].Name = $"采集时通道 {i + 1}";
                    Require(vm.ApplySignalSetup(edit.Snapshot(), edit.SnapshotCatalog()), "Fixture setup failed"); var recorded = vm.SignalCaptureSetup;
                    vm.SelectedTab = 9; window.Show(); await Idle(); var view = Descendants(window).OfType<SignalCaptureView>().Single();
                    var path = Path.Combine(output, stage + ".mtsignal"); await vm.StartSignalRecordingAsync(path); vm.SelectedTab = 9; await Idle();
                    var hasSamples = stage == "recorded"; Require((vm.SignalLivePlot is not null) == hasSamples, "Unexpected preview fixture state");
                    var hash = File.Exists(path) ? SHA256.HashData(await File.ReadAllBytesAsync(path)) : null;
                    edit = vm.CreateSignalSetupEditor(); while (edit.Channels.Count > 2) edit.RemoveChannel();
                    for (var i = 0; i < edit.Channels.Count; i++) edit.Channels[i].Name = $"后续通道 {i + 1}";
                    Require(vm.ApplySignalSetup(edit.Snapshot(), edit.SnapshotCatalog()), "Future setup apply failed"); var configured = vm.SignalCaptureSetup;
                    var expected = (hasSamples ? recorded : configured).Channels.Select(c => c.Name).ToArray();
                    await Capture(); probe.Recover();
                    var project = Path.Combine(output, stage + ".mtproj"); Require(await vm.SaveProjectAsync(project), vm.ErrorMessage);
                    Require(await vm.OpenProjectAsync(project), vm.ErrorMessage); vm.SelectedTab = 9; await Idle();
                    Require(vm.SignalLivePlot is null && vm.SignalCaptureSetup.Channels.SequenceEqual(configured.Channels), "Reopen retained live preview or lost future setup");
                    // A compact page exposes one channel at a time through its real layout.
                    window.Width = 760; window.Height = 600; await Idle();
                    Require(vm.SignalPreviewGroups.Count == configured.Channels.Count && vm.SignalPreviewGroups.Select(c => c.Label).SequenceEqual(configured.Channels.Select((c, i) => $"预览 {i + 1} · {c.Name}")), "Reopened preview labels do not match current setup");
                    if (hash is not null)
                    {
                        var reopenedHash = SHA256.HashData(await File.ReadAllBytesAsync(path));
                        Require(hash.SequenceEqual(reopenedHash), "Original fixture record changed");
                    }
                    Require(provider.OpenCalls == (stage == "preflight" ? 0 : 1), "Unexpected fixture acquisition calls"); opens += provider.OpenCalls;
                    async Task Capture()
                    {
                        foreach (var width in new[] { 760, 1200 })
                        {
                            window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle();
                            var selector = (ComboBox)view.FindName("PreviewGroup");
                            if (width == 760)
                            {
                                Require(vm.SignalPreviewGroups.Select(c => c.Label).SequenceEqual(expected.Select((name, i) => $"预览 {i + 1} · {name}")), "Compact preview names use the wrong context");
                                selector.SelectedValue = expected.Length - 1; await Idle();
                            }
                            Require(Equals(selector.SelectedValue, vm.SelectedSignalPreviewGroup), "Visible group selection disagrees with model");
                            if (hasSamples) Require(vm.SignalLivePlot!.Series.Any(s => s.Title == expected[^1]), "Resize lost the previously shown channel");
                            var image = Path.Combine(output, $"{stage}-{width}.png"); await RenderVersionWindow(window, image, width, width == 760 ? 600 : 820); screenshots.Add(image);
                        }
                    }
                    async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
                }
                finally { vm.StopSignalOperation(); window.DataContext = null; vm.DisposeSignals(); window.Close(); }
            }
            Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", Screenshots = screenshots,
                BindingErrors = errors.Messages, RealHardwareCalls = 0, FixtureOpenCalls = opens, SystemClipboardModified = false,
                EmptyPreviewUsesCurrentSetup = true, PopulatedPreviewKeepsRecordedNames = true, SavedAndReopened = true, RawRecordsUnchanged = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Capture preview context UI passed: " + output);
        }
        finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previous; }
    }
}
