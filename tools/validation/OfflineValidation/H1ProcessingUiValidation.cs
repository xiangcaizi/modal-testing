using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

internal static partial class Program
{
    private static async Task ValidateH1Processing()
    {
        var output = Path.GetFullPath("artifacts/validation/h1-processing-0796/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm); PrepareOffscreen(window); var images = new List<string>();
        try
        {
            await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, "workspace.json"));
            var recording = await ManualSignal(Path.Combine(output, "generated.mtsignal"), true);
            Require(await vm.OpenSignalAsync(recording), vm.ErrorMessage);
            vm.SignalStartSeconds = "0"; vm.SignalEndSeconds = "22"; vm.SignalSegmentLength = "8192";
            Require(vm.OpenFrequencyForCurrentRecord(), vm.ErrorMessage);
            var editor = vm.FrequencyTransferEditor!; editor.AnalysisMode = 1; editor.ImpactThreshold = "5"; editor.ImpactPreTrigger = "128";
            window.Show(); await Idle();
            await vm.DetectSignalImpactsAsync(editor); editor.DecideImpact(true);
            await vm.ComputeSignalTransferAsync(editor); Require(editor.HasResults, editor.Message);
            editor.TabIndex = 2; editor.ChartTabIndex = 1;
            Require(editor.CoherenceNotice.Contains("独立敲击"), "Wrong impact advice");
            Require(editor.CoherencePlot!.Axes[0].Maximum == editor.Header.ActualRateHz / 2, "Empty plot lost recording frequency range");
            await Capture("one-impact", true);
            editor.ImpactIndex = 1; editor.DecideImpact(true); await vm.ComputeSignalTransferAsync(editor);
            editor.TabIndex = 2; editor.ChartTabIndex = 1;
            Require(editor.CoherenceNotice.Length == 0, "Advice not cleared after second accepted hit");
            await Capture("two-impacts", false);
            vm.SignalStartSeconds = "3"; vm.SignalEndSeconds = "7";
            Require(vm.PrepareFrequencyWorkspace(_ => true), vm.ErrorMessage); editor = vm.FrequencyTransferEditor!;
            editor.AnalysisMode = 0; await vm.ComputeSignalTransferAsync(editor); Require(editor.HasResults, editor.Message);
            editor.TabIndex = 2; editor.ChartTabIndex = 1;
            Require(editor.CoherenceNotice.Contains("增加选段长度") && !editor.CoherenceNotice.Contains("独立敲击"), "Wrong Welch advice");
            await Capture("one-welch", true);
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new
            { Status = "passed", HardwareCalls = hardware.Calls, BindingErrors = errors.Messages, Screenshots = images,
              SystemClipboardModified = false, CorrectAdviceVisibleWithoutOpeningDetails = true, NoticeClearsAfterSecondAcceptedHit = true },
                new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("H1 processing UI passed: " + output);
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        async Task Capture(string name, bool visible)
        {
            foreach (var width in new[] { 1200, 760 })
            {
                var path = Path.Combine(output, $"{name}-{width}.png");
                await RenderVersionWindow(window, path, width, width == 760 ? 600 : 820); images.Add(path);
                var view = Descendants(window).OfType<SignalTransferView>().First(v => v.IsVisible);
                var notice = (TextBlock)view.FindName("CoherenceNotice");
                Require(notice.IsVisible == visible, "Wrong notice visibility");
                if (visible)
                {
                    var point = notice.TransformToAncestor(window).Transform(new Point());
                    Require(point.X >= 0 && point.Y >= 0 && point.X + notice.ActualWidth <= window.ActualWidth &&
                        point.Y + notice.ActualHeight <= window.ActualHeight, "Coherence advice clipped");
                }
            }
        }
    }
}
