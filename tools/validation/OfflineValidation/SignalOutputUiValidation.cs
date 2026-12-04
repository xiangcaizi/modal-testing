using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

internal static partial class Program
{
    private static async Task ValidateSignalOutput()
    {
        var output = Path.GetFullPath("artifacts/validation/signal-output/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm); PrepareOffscreen(window); var images = new List<string>();
        try
        {
            await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, "workspace.json"));
            Require(await vm.OpenSignalAsync(await ManualSignal(Path.Combine(output, "generated.mtsignal"), false)), vm.ErrorMessage);
            await vm.AnalyzeSignalAsync(); Require(!vm.HasError, vm.ErrorMessage);
            var project = Path.Combine(output, "saved.mtproj"); Require(await vm.SaveProjectAsync(project), vm.ErrorMessage);
            var protectedFiles = new[] { project, vm.SignalFilePath }.ToDictionary(p => p, p => SHA256.HashData(File.ReadAllBytes(p)));
            vm.SelectedTab = 10; window.Show(); await Idle();
            var view = Descendants(window).OfType<SignalAnalysisView>().Single();
            Descendants(view).OfType<TabItem>().Single(t => Equals(t.Header, "统计与导出")).IsSelected = true; await Idle();
            var result = vm.SignalResult; var plot = vm.SignalSpectrumPlot; var statistics = vm.SignalStatistics;
            var export = Descendants(view).OfType<Button>().Single(b => Equals(b.Tag, "spectrum"));
            foreach (var item in new[] { ("wrong-extension", Path.Combine(output, "output.txt")), ("protected-project", project), ("missing-folder", Path.Combine(output, "missing", "output.csv")) })
            {
                await vm.SaveSignalOutputAsync(item.Item2, "spectrum"); await Idle();
                Require(vm.HasError && vm.StatusText.Contains("未保存"), "Output failure did not update message and status");
                Require(Descendants(window).OfType<TextBlock>().Any(t => t.IsVisible && t.Text == vm.ErrorMessage), "Error not visible in the main window");
                Require(((Border)view.FindName("RecordDetailsPanel")).Visibility == Visibility.Collapsed && ((Button)view.FindName("RecordDetailsToggle")).IsEnabled,
                    "Export error forced unrelated record details open");
                CheckState(); await Capture(item.Item1);
            }
            var valid = Path.Combine(output, "retry.csv"); await vm.SaveSignalOutputAsync(valid, "spectrum"); await Idle();
            Require(!vm.HasError && vm.StatusText.Contains("已保存") && File.Exists(valid), "Output retry failed"); CheckState(); await Capture("retry");
            foreach (var pair in protectedFiles) Require(pair.Value.SequenceEqual(SHA256.HashData(File.ReadAllBytes(pair.Key))), "Protected file changed");
            Require(await vm.OpenProjectAsync(project), vm.ErrorMessage); Require(vm.SignalResult is not null, "Saved analysis not restored");
            Require(hardware.Calls == 0, "Hardware used"); Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", HardwareCalls = hardware.Calls,
                BindingErrors = errors.Messages, Screenshots = images, SystemClipboardModified = false, Source = "generated signals only; native file dialogs not automated" }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal output UI passed: " + output);

            void CheckState()
            {
                Require(export.IsEnabled && !vm.IsBusy && !vm.CanCancelSignalProcessing && !vm.IsDirty, "Output failure changed readiness or dirty state");
                Require(ReferenceEquals(result, vm.SignalResult) && ReferenceEquals(plot, vm.SignalSpectrumPlot) && ReferenceEquals(statistics, vm.SignalStatistics), "Output changed current results");
            }
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        async Task Capture(string name)
        {
            foreach (var width in new[] { 1200, 760 })
            { var path = Path.Combine(output, $"{name}-{width}.png"); await RenderVersionWindow(window, path, width, width == 760 ? 600 : 820); images.Add(path); }
        }
    }
}
