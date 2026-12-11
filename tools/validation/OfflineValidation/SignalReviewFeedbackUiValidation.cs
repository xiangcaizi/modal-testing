using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using OxyPlot;
using OxyPlot.Wpf;

internal static partial class Program
{
    private static async Task ValidateSignalReviewFeedback()
    {
        var output = Path.GetFullPath("artifacts/validation/review-feedback/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var previous = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm); PrepareOffscreen(window); var images = new List<string>();
        try
        {
            await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, "workspace.json"));
            var recording = await ManualSignal(Path.Combine(output, "generated-impacts.mtsignal"), true);
            var hash = SHA256.HashData(File.ReadAllBytes(recording));
            Require(await vm.OpenSignalAsync(recording), vm.ErrorMessage); vm.SignalStartSeconds = "0"; vm.SignalEndSeconds = "22"; vm.SignalSegmentLength = "8192";
            Require(vm.OpenFrequencyForCurrentRecord(), vm.ErrorMessage); var editor = vm.FrequencyTransferEditor!;
            editor.AnalysisMode = 1; editor.ImpactThreshold = "5"; editor.ImpactPreTrigger = "128"; editor.TabIndex = 1;
            window.Show(); await Idle();
            var view = (SignalTransferView)Descendants(window).OfType<FrequencyWorkspaceView>().Single().FindName("TransferWorkspace");
            Click((Button)view.FindName("DetectImpacts")); await Finished(); editor.AcceptCleanImpacts(); editor.ImpactIndex = 1;
            editor.RejectReason = "练习排除原因"; editor.DecideImpact(false);
            Click((Button)view.FindName("ComputeTransfer")); await Finished(); var results = editor.Results;
            editor.TabIndex = 1; editor.ImpactTabIndex = 1; await Idle();
            var reject = Descendants(view).OfType<Button>().Single(b => Equals(b.Content, "排除所选"));
            Require(!reject.IsEnabled && editor.HasResults, "Repeated rejection should be unavailable without clearing H1"); await Capture("unchanged-rejection");
            var preview = Descendants(view).OfType<Button>().Single(b => Equals(b.Content, "查看所选波形")); Click(preview); await Finished();
            var waveform = editor.ImpactPlot;
            editor.ImpactResponseIndex = editor.ImpactResponseIndex; editor.ImpactThreshold = editor.ImpactThreshold;
            editor.ImpactPreTrigger = editor.ImpactPreTrigger; editor.ImpactTail = editor.ImpactTail; editor.ImpactPreLimit = editor.ImpactPreLimit;
            await Idle(); Require(ReferenceEquals(waveform, editor.ImpactPlot) && ReferenceEquals(results, editor.Results), "Unchanged inputs cleared output"); await Capture("unchanged-response");
            editor.MinimumHz = "20"; editor.MaximumHz = "220"; editor.TabIndex = 2; await Idle();
            var notice = (TextBlock)view.FindName("BandSelectionErrorText");
            var chartTabs = (TabControl)view.FindName("ChartTabs");
            for (var chart = 0; chart < 4; chart++)
            {
                chartTabs.SetCurrentValue(Selector.SelectedIndexProperty, chart); editor.SetBandFromPlot(100.01, 100.02); await Idle();
                Require(notice.IsVisible && notice.Text.Contains("未更改") && editor.MinimumHz == "20" && editor.MaximumHz == "220", "Rejected drag feedback is missing or altered the band");
                await Capture("rejected-band-" + chart);
                editor.SelectBand = true;
                var plot = (PlotView)view.FindName(new[] { "TransferPlot", "CoherencePlot", "ForcePlot", "ResponsePlot" }[chart]);
                var original = plot.Model; var annotations = original.Annotations.ToArray();
                Require(view.BeginBandSelection(plot, BandPoint(original, 80)), "Cannot start band gesture");
                var curve = Descendants(view).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "H1 曲线类型");
                Require(curve.IsEnabled == (chart == 0), "H1 curve selector is available on the wrong chart");
                if (chart == 0) curve.SetCurrentValue(Selector.SelectedIndexProperty, (editor.Curve + 1) % 4);
                else { editor.Busy = true; editor.Busy = false; }
                await Idle();
                Require(original.Annotations.SequenceEqual(annotations) && !view.FinishBandSelection(BandPoint(plot.Model, 160)), "Stale band gesture survived a curve change");
                Require(editor.MinimumHz == "20" && editor.MaximumHz == "220" && ReferenceEquals(results, editor.Results), "Cancelled gesture changed band or H1");
                await Capture("cancelled-gesture-" + chart);
            }
            var selectedCurve = editor.Curve;
            chartTabs.SetCurrentValue(Selector.SelectedIndexProperty, 0); await Idle();
            var restoredCurve = Descendants(view).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "H1 曲线类型");
            Require(restoredCurve.IsEnabled && restoredCurve.SelectedIndex == selectedCurve, "Returning to H1 lost its display form");
            editor.SetBandFromPlot(200, 25); await Idle(); Require(!notice.IsVisible && editor.MinimumHz == "25" && editor.MaximumHz == "200", "Corrected band did not clear feedback");
            await Capture("corrected-band");
            var project = Path.Combine(output, "saved.mtproj"); Require(await vm.SaveProjectAsync(project), vm.ErrorMessage);
            editor.SetBandFromPlot(100.01, 100.02); Require(!vm.IsDirty, "Rejected drag dirtied saved draft");
            Require(await vm.OpenProjectAsync(project), vm.ErrorMessage); var restored = vm.FrequencyTransferEditor!;
            Require(restored.MinimumHz == "25" && restored.MaximumHz == "200" && restored.BandSelectionError.Length == 0 &&
                results.Select(r => r.Fingerprint).SequenceEqual(restored.Results.Select(r => r.Fingerprint)), "Reopen changed results or persisted transient feedback");
            Require(hash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(recording))), "Recording changed");
            vm.NewProject(); await vm.CaptureFixtureAsync(false); vm.AcceptImpactCommand.Execute(null); await vm.ComputeSpectraAsync();
            vm.SelectedFrequencySourceKind = FrequencySourceKind.LegacyImpacts; vm.SelectedTab = 4; await Idle();
            var legacy = Descendants(window).OfType<SpectraView>().Single(v => v.IsVisible);
            var legacyTabs = (TabControl)legacy.FindName("SpectralTabs"); legacyTabs.SetCurrentValue(Selector.SelectedIndexProperty, 0);
            await Idle(); await Capture("legacy-h1-units");
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", HardwareCalls = hardware.Calls,
                BindingErrors = errors.Messages, Screenshots = images, SystemClipboardModified = false, Source = "Generated impacts; direct band-selection handler and actual review buttons" }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal review feedback UI passed: " + output);
            void Click(Button button) { Require(button.IsEnabled && button.IsVisible, "Unavailable: " + button.Content); button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            static Point BandPoint(PlotModel model, double hz) => new(model.Axes[0].Transform(hz), model.PlotArea.Top + model.PlotArea.Height / 2);
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previous; }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        async Task Finished() { var deadline = DateTime.UtcNow.AddSeconds(20); while (vm.IsBusy && DateTime.UtcNow < deadline) await Task.Delay(5); Require(!vm.IsBusy, "Operation timeout"); await Idle(); }
        async Task Capture(string name)
        { foreach (var width in new[] { 1200, 760 }) { var path = Path.Combine(output, $"{name}-{width}.png"); await RenderVersionWindow(window, path, width, width == 760 ? 600 : 820); images.Add(path); } }
    }
}
