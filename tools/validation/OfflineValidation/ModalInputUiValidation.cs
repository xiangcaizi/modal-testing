using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using ModalTesting.Core.Acquisition;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateModalInputUi()
    {
        var output = Path.GetFullPath("artifacts/validation/modal-input-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var level = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error; PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware); Window? window = null; var images = new List<string>();
        try
        {
            var raw = new SignalTransferFixture.Reader(); var path = Path.Combine(output, "source.mtsignal");
            await using (var writer = await SignalFileWriter.CreateAsync(path, raw.Header))
            {
                await writer.AppendAsync(new RawVoltageBlock(0, 3, Enumerable.Range(0, (int)raw.SampleCount).SelectMany(i => raw.Values.Select(c => c[i]))));
                await writer.CompleteAsync(raw.Footer);
            }
            await vm.OpenSignalAsync(path); vm.SignalStartSeconds = "0"; vm.SignalEndSeconds = "3"; vm.SignalSegmentLength = "512"; vm.SignalOverlap = 0;
            vm.SignalWindow = vm.SignalWindows.Single(w => w.Kind == ModalTesting.Core.Signals.SignalWindow.Rectangular);
            var editor = vm.CreateSignalTransferEditor(); editor.Responses[1].Included = false; await vm.ComputeSignalTransferAsync(editor);
            editor.MinimumHz = "90"; editor.MaximumHz = "180"; Require(vm.AddSignalTransferMeasurements(editor), editor.Message);
            vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced);
            vm.AnalysisMinimum = "118"; vm.AnalysisMaximum = "180"; vm.AdvancedLowOrder = "2"; vm.AdvancedHighOrder = "6";
            await vm.RunAnalysisAsync(); Require(!vm.HasError, vm.ErrorMessage);
            vm.AdvancedCandidate = vm.AdvancedRows.OrderBy(r => Math.Abs(r.Pole.FrequencyHz - 120)).First();
            var baseline = vm.AdvancedModal;
            window = new ModalInputDiagnosisWindow(vm); PrepareOffscreen(window); window.Show();
            var scroll = (ScrollViewer)window.FindName("DiagnosisScroll");
            foreach (var (width, height, name) in new[] { (1200, 820, "wide"), (900, 700, "compact"), (700, 600, "small") })
            {
                scroll.ScrollToTop(); await Render("coverage-" + name, width, height);
                scroll.ScrollToBottom(); await Render("resolution-" + name, width, height);
            }
            Require(((Button)window.FindName("ApplyInputBand")).IsEnabled, "Band action disabled");
            Require(((Button)window.FindName("PrepareFinerInput")).IsEnabled, "Resolution action disabled");
            vm.AdvancedHighOrder = "8"; await System.Windows.Threading.Dispatcher.Yield();
            Require(!((Button)window.FindName("ApplyInputBand")).IsEnabled, "Pending parameters left actions enabled"); vm.AdvancedHighOrder = "6";
            Require(ReferenceEquals(baseline, vm.AdvancedModal), "Inspection changed scan");
            window.Close(); window = null;
            foreach (var (step, heading) in new[] { (CandidateNextStep.Coverage, "CoverageHeading"), (CandidateNextStep.Resolution, "ResolutionHeading"), (CandidateNextStep.Noise, "NoiseHeading") })
            {
                window = new ModalInputDiagnosisWindow(vm, step) { Width = 700, Height = 600 }; PrepareOffscreen(window); window.Show();
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                await Render("direct-" + step, 700, 600);
                var target = (FrameworkElement)window.FindName(heading); var targetScroll = (ScrollViewer)window.FindName("DiagnosisScroll");
                var y = target.TransformToAncestor(targetScroll).Transform(new Point()).Y;
                Require(y >= -1 && y < targetScroll.ViewportHeight, "Advice target not visible");
                Require(ReferenceEquals(baseline, vm.AdvancedModal), "Opening advice changed result");
                window.Close(); window = null;
            }
            await ValidateCandidateAdviceNavigation(vm);
            Require(vm.ApplyModalInputBand(), vm.ErrorMessage); await vm.RunAnalysisAsync(); Require(!vm.HasError, vm.ErrorMessage);
            vm.AnalysisVersionName = "频段修正后"; Require(vm.SaveSingleAnalysisVersion(), vm.ErrorMessage);
            window = new AnalysisVersionsWindow(vm, true); PrepareOffscreen(window); window.Show();
            ((Expander)window.FindName("VersionInputExpander")).IsExpanded = true; await Render("comparison-small", 760, 600);
            window.Close(); window = null;
            var project = Path.Combine(output, "diagnosed.mtproj"); Require(await vm.SaveProjectAsync(project) && await vm.OpenProjectAsync(project), vm.ErrorMessage);
            Require(vm.AnalysisVersions.Count == 2, "Versions did not round trip");
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { HardwareCalls = hardware.Calls, BindingErrors = errors.Messages,
                PendingGuardVerified = true, BaselineRetained = true, VersionsReopened = true, AdviceSectionsVisible = true, AdviceButtonNavigationVerified = true, Screenshots = images }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Modal input UI validation: " + output);
        }
        finally { window?.Close(); vm.DisposeSignals(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = level; }
        async Task Render(string name, int width, int height)
        { var path = Path.Combine(output, name + ".png"); await RenderVersionWindow(window!, path, width, height); images.Add(path); }
    }

    private static async Task ValidateCandidateAdviceNavigation(MainWindowViewModel vm)
    {
        var view = new ModalAnalysisView { DataContext = vm };
        var host = new Window { Content = view, Width = 1000, Height = 760 }; PrepareOffscreen(host);
        try
        {
            host.Show();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var advice = vm.SingleCandidateNextStep!;
            Require(advice.Step == CandidateNextStep.Coverage, "Fixture did not expose coverage action");
            var before = vm.AdvancedModal; var keys = vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToArray();
            var inspect = host.Dispatcher.InvokeAsync(async () =>
            {
                Window? child = null;
                try
                {
                    child = Application.Current.Windows.Cast<Window>().Single(w => w.Owner == host);
                    Require(child is ModalInputDiagnosisWindow, "Action opened wrong destination");
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    Require(vm.AdvancedCandidate?.Pole.Key == advice.TargetKey, "Action lost evidence candidate");
                    var scroll = (ScrollViewer)child.FindName("DiagnosisScroll"); var heading = (FrameworkElement)child.FindName("CoverageHeading");
                    var y = heading.TransformToAncestor(scroll).Transform(new Point()).Y;
                    Require(y >= -1 && y < scroll.ViewportHeight, "Action did not reveal coverage section");
                }
                finally { child?.Close(); }
            }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            ((Button)view.FindName("CandidateNextAction")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await inspect.Task.Unwrap();
            Require(ReferenceEquals(before, vm.AdvancedModal) && keys.SequenceEqual(vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key)), "Advice navigation changed saved result or selection");
        }
        finally { host.Close(); view.DataContext = null; }
    }
}
