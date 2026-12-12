using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MathNet.Numerics.IntegralTransforms;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.Storage.Signals;

internal static partial class Program
{
    // Reproducible teaching data, never an acquisition source and never labelled as measured.
    private static async Task BuildUserManualAssets()
    {
        var output = Path.GetFullPath("artifacts/user-manual/0.79.20-release");
        var bundle = Path.Combine(output, "ModalTesting-0.79.20-操作手册与练习");
        var cases = Path.Combine(bundle, "练习数据"); var answers = Path.Combine(bundle, "参考结果");
        var shots = Path.Combine(output, "source-images");
        foreach (var dir in new[] { output, bundle, cases, answers, shots }) Directory.CreateDirectory(dir);
        var hardware = new UnifiedNoHardware();
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var reports = new List<object>();
        var signal = await ManualSignal(Path.Combine(cases, "01-双频信号.mtsignal"), false);
        var impacts = await ManualSignal(Path.Combine(cases, "02-三次敲击.mtsignal"), true);
        var matrixSignals = new[] { await ManualSignal(Path.Combine(cases, "04-X方向敲击.mtsignal"), true, 0), await ManualSignal(Path.Combine(cases, "04-Y方向敲击.mtsignal"), true, 1) };
        var hashes = new[] { signal, impacts }.Concat(matrixSignals).ToDictionary(p => p, p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))));
        var vm = new MainWindowViewModel(hardware); var window = new MainWindow(vm); PrepareOffscreen(window); window.Show();
        try
        {
            await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, "isolated-workspace.json"));
            vm.NewProject(); vm.SelectedTab = 0;
            await Shot("01-home");
            vm.SelectedTab = 10;
            await Shot("02-open-record");
            await vm.OpenSignalAsync(signal); Require(vm.HasSignalRecording, vm.ErrorMessage);
            vm.SignalCurve = vm.SignalCurves.Single(c => c.Kind == 0);
            vm.SelectedSignalChannel = 0; vm.SignalStartSeconds = "0"; vm.SignalEndSeconds = "8";
            vm.SignalSegmentLength = "4096"; vm.SignalWindow = vm.SignalWindows.Single(w => w.Kind == SignalWindow.Hann); vm.SignalOverlap = 50; vm.SignalRemoveMean = true;
            await Shot("03-signal-range");
            await vm.AnalyzeSignalAsync(); Require(vm.SignalResult is not null, vm.ErrorMessage);
            var analysis = Descendants((FrameworkElement)window.Content).OfType<SignalAnalysisView>().Single();
            ((ComboBox)analysis.FindName("PlotLayoutSelector")).SelectedIndex = 3;
            vm.SignalSpectrumPlot!.Axes.First(a => a.Position == OxyPlot.Axes.AxisPosition.Bottom).Zoom(0, 250); vm.SignalSpectrumPlot.InvalidatePlot(false);
            await Shot("04-fft");
            ((ComboBox)analysis.FindName("PlotLayoutSelector")).SelectedIndex = 2;
            vm.SignalTimePlot!.Axes.First(a => a.Position == OxyPlot.Axes.AxisPosition.Bottom).Zoom(0, .1); vm.SignalTimePlot.InvalidatePlot(false);
            await vm.RefreshSignalViewportAsync(0, .1, 798);
            await Shot("04b-time-detail");
            ((ComboBox)analysis.FindName("PlotLayoutSelector")).SelectedIndex = 3;
            var result = vm.SignalResult!;
            var peaks = new[] { 50d, 120d }.Select(hz => result.Spectrum.MinBy(p => Math.Abs(p.FrequencyHz - hz))!).ToArray();
            Require(Math.Abs(peaks[0].FftPeakAmplitude - 2) < 1e-8 && Math.Abs(peaks[1].FftPeakAmplitude - 1) < 1e-8, "Teaching FFT amplitudes differ from truth.");
            ((TabControl)analysis.FindName("ResultTabs")).SelectedIndex = 1;
            await Shot("05-statistics");
            await vm.SaveSignalOutputAsync(Path.Combine(answers, "01-频谱.csv"), "spectrum");
            await vm.SaveSignalOutputAsync(Path.Combine(answers, "01-时域.csv"), "time");
            Require(await vm.SaveProjectAsync(Path.Combine(answers, "01-后处理完成.mtproj")), vm.ErrorMessage);
            reports.Add(new { Case = 1, SampleRate = 2048, Duration = 12, AnalysisRange = new[] { 0, 8 }, Segment = 4096,
                Resolution = .5, result.AverageCount, result.Statistics, Peaks = peaks });
            ((TabControl)analysis.FindName("ResultTabs")).SelectedIndex = 0;
            vm.SignalCurve = vm.SignalCurves.Last(); await Shot("06-psd");
            vm.SignalCurve = vm.SignalCurves[0];
            ((Button)analysis.FindName("ReadoutsToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            vm.SignalFrequencyInput = "50"; await vm.PinSignalInputAsync(false, 1);
            vm.SignalFrequencyInput = "120"; await vm.PinSignalInputAsync(false, 2);
            vm.SignalCurve = vm.SignalCurves[2];
            Require(vm.SignalFrequencyA?.FrequencyHz == 50 && vm.SignalFrequencyB?.FrequencyHz == 120 &&
                Math.Abs(vm.SignalFrequencyA.Value - 8d / 3) < 1e-8 && Math.Abs(vm.SignalFrequencyB.Value - 2d / 3) < 1e-8,
                "Manual spectrum switch lost cursor frequencies or retained old values");
            ((ScrollViewer)analysis.FindName("PlotScroll")).ScrollToBottom();
            await Shot("06c-spectrum-cursors", (FrameworkElement)analysis.FindName("FrequencyCursorReadout"));
            vm.ClearSignalReadings();
            ((Button)analysis.FindName("ReadoutsToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ((TabControl)analysis.FindName("ResultTabs")).SelectedIndex = 2; await Shot("07-signal-quality");
            var navigation = await BuildManualSignalNavigation(vm, analysis, cases, answers, Shot);

            await PrepareRegionSpectra(vm, signal);
            ((TabItem)analysis.FindName("SignalRegionsTab")).IsSelected = true;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            var regions = Descendants(window).OfType<SignalRegionsView>().Single();
            ((ComboBox)regions.FindName("RegionPageSelector")).SelectedIndex = 3;
            vm.SignalComparisonPlot!.Axes[0].Zoom(60, 200);
            ((ComboBox)regions.FindName("ComparisonCurve")).SelectedIndex = 0;
            await Shot("06a-region-spectrum");
            Require(vm.SignalComparisonPlot.Axes[0].ActualMinimum == 60, "Manual region frequency view was lost");
            using (var detail = new ManualWindowLifetime(new SignalComparisonWindow(vm) { Owner = window }))
                await Capture(detail.Window, "06b-region-expanded");
            vm.ResetSignalComparisonZoom();

            vm.NewProject(); await vm.OpenSignalAsync(impacts); vm.SelectedTab = 10;
            vm.SelectedSignalChannel = 0; vm.SignalStartSeconds = "0"; vm.SignalEndSeconds = "22"; vm.SignalSegmentLength = "8192";
            ((TabControl)analysis.FindName("ResultTabs")).SelectedIndex = 0;
            ((ComboBox)analysis.FindName("PlotLayoutSelector")).SelectedIndex = 2;
            await Shot("08-impact-record");
            Require(vm.OpenFrequencyForCurrentRecord(), vm.ErrorMessage);
            var transfer = vm.FrequencyTransferEditor!;
            transfer.ReferenceIndex = 0; transfer.AnalysisMode = 1;
            foreach (var response in transfer.Responses) response.Included = response.Index != 0;
            transfer.ImpactThreshold = "5"; transfer.ImpactPreTrigger = "128";
            await Shot("09-impact-channels");
            var frequency = Descendants((FrameworkElement)window.Content).OfType<FrequencyWorkspaceView>().Single();
            var transferView = (SignalTransferView)frequency.FindName("TransferWorkspace");
            ((TabControl)transferView.FindName("TransferTabs")).SelectedIndex = 1;
            await Shot("10-impact-settings");
            await vm.DetectSignalImpactsAsync(transfer); Require(transfer.ImpactRows.Count == 3, transfer.Message);
            ((TabControl)transferView.FindName("ImpactTabs")).SelectedIndex = 1;
            await Shot("11-impact-review");
            transfer.ImpactIndex = 0; transfer.ImpactResponseIndex = 2;
            await vm.PreviewSignalImpactAsync(transfer);
            ((TabControl)transferView.FindName("ImpactTabs")).SelectedIndex = 2;
            await Shot("12-impact-waveform");
            transfer.ImpactPlot!.Axes[0].Zoom(-.02, .25); transfer.ImpactPlot.InvalidatePlot(false);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            var impactView = (OxyPlot.Wpf.PlotView)transferView.FindName("ImpactWaveformPlot");
            var impactLine = (OxyPlot.Series.LineSeries)transfer.ImpactPlot.Series[1];
            var impactPoint = impactLine.Points.First(p => p.X >= .02);
            var impactHit = impactLine.GetNearestPoint(impactLine.Transform(impactPoint), false)!;
            Require(impactHit.Text.Contains("相对触发时间:") && impactHit.Text.Contains("m/s²"), "Impact readout units missing");
            ((OxyPlot.IPlotView)impactView).ShowTracker(impactHit);
            await Shot("12a-impact-readout");
            ((OxyPlot.IPlotView)impactView).HideTracker();
            ((Button)transferView.FindName("ResetImpactZoom")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            transfer.AcceptCleanImpacts(); Require(transfer.ImpactReview?.AcceptedCount == 3, string.Join(";", transfer.ImpactRows.Select(r => r.Quality)));
            await vm.ComputeSignalTransferAsync(transfer); Require(transfer.Results.Count == 3, transfer.Message);
            transfer.MinimumHz = "20"; transfer.MaximumHz = "220"; transfer.ResultIndex = 2;
            ((TabControl)transferView.FindName("TransferTabs")).SelectedIndex = 2;
            await Shot("13-h1");
            transfer.Curve = 1;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            var trackerView = (OxyPlot.Wpf.PlotView)transferView.FindName("TransferPlot");
            var trackerLine = (OxyPlot.Series.LineSeries)transfer.H1Plot!.Series[0];
            var trackerHit = trackerLine.GetNearestPoint(trackerLine.Transform(trackerLine.Points[248]), false)!;
            Require(trackerHit.Text.Contains("相位:") && trackerHit.Text.Contains("°"), "H1 phase readout missing");
            ((OxyPlot.IPlotView)trackerView).ShowTracker(trackerHit);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            Require(Descendants(trackerView).OfType<TextBlock>().Any(t => t.IsVisible && t.Text.Trim() == trackerHit.Text.Trim()), "H1 tracker not rendered");
            await Shot("13a-h1-tracker");
            ((OxyPlot.IPlotView)trackerView).HideTracker(); transfer.Curve = 0;
            ((TabControl)transferView.FindName("ChartTabs")).SelectedIndex = 1;
            await Shot("14-coherence");
            transfer.CoherencePlot!.Axes[0].Zoom(20, 220);
            transfer.CoherencePlot.Axes[1].Zoom(.99997, 1.00001);
            transfer.CoherencePlot.InvalidatePlot(false);
            await Shot("14d-coherence-zoom");
            CheckAxisLabels(transfer.CoherencePlot, 1);
            transfer.ResetFrequencyZoom();
            transfer.TabIndex = 3;
            Require(transfer.BandEvidence.Contains("最小 1 / 中位 1"), "Teaching coherence summary differs from expected values");
            await Shot("14b-band-evidence");
            var completeResults = transfer.Results;
            var emptySpectrum = new ModalTesting.Core.Signals.SignalTransferSpectrum(completeResults[0].Source,
                completeResults[0].Bins.Select(b => new ModalTesting.Core.Acquisition.SpectralDensity(0, 1, System.Numerics.Complex.Zero)));
            transfer.Publish([emptySpectrum]); transfer.TabIndex = 2; transfer.ChartTabIndex = 2;
            Require(transfer.ForceSpectrumNotice.Length > 0, "Missing zero spectrum explanation");
            await Shot("14c-empty-spectrum", (FrameworkElement)transferView.FindName("ForceSpectrumNotice"));
            transfer.Publish(completeResults); transfer.ResultIndex = 2;
            var threeImpactReview = transfer.ImpactReview!;
            var threeImpactFingerprints = transfer.Results.Select(r => r.Fingerprint).ToArray();
            foreach (var index in new[] { 1, 2 }) { transfer.ImpactIndex = index; transfer.RejectReason = "单次相干教学对照"; transfer.DecideImpact(false); }
            await vm.ComputeSignalTransferAsync(transfer);
            transfer.TabIndex = 2; transfer.ChartTabIndex = 1;
            Require(transfer.CoherenceNotice.Contains("独立敲击"), "Single impact advice missing");
            await Shot("14a-single-coherence", (FrameworkElement)transferView.FindName("CoherenceNotice"));
            transfer.RestoreImpacts(threeImpactReview); await vm.ComputeSignalTransferAsync(transfer);
            Require(threeImpactFingerprints.SequenceEqual(transfer.Results.Select(r => r.Fingerprint)) && transfer.CoherenceNotice.Length == 0, "Reaccepting impacts changed H1");
            transfer.MinimumHz = "20"; transfer.MaximumHz = "220"; transfer.ResultIndex = 2;
            vm.EnterModalFromFrequency(); Require(vm.CurrentSignalTransfer is not null, vm.ErrorMessage);
            Require(await vm.SaveProjectAsync(Path.Combine(cases, "03-频响已准备.mtproj")), vm.ErrorMessage);
            vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Joint);
            vm.AnalysisMinimum = "20"; vm.AnalysisMaximum = "220"; vm.AnalysisSeeds = "60,150";
            var initialEditor = vm.CreateLocalBoundsEditor(false) ?? throw new Exception(vm.ErrorMessage);
            using (var boundsDialog = new ManualWindowLifetime(new LocalModalBoundsWindow(initialEditor) { Owner = window }))
            {
                initialEditor.Rows[0].MinimumHz = "40"; initialEditor.Rows[0].MaximumHz = "100";
                initialEditor.Rows[1].MinimumHz = "110"; initialEditor.Rows[1].MaximumHz = "190";
                initialEditor.Rows[0].MaximumDampingPercent = "40";initialEditor.Rows[1].MaximumDampingPercent = "40";
                initialEditor.Rows[0].MaximumHz = "120";
                await Capture(boundsDialog.Window, "15d-initial-errors");
                Require(!initialEditor.CanApply && !((Button)boundsDialog.Window.FindName("ApplyBounds")).IsEnabled, "Invalid initial bounds allowed");
                initialEditor.Rows[0].MaximumHz = "100";
                Require(initialEditor.CanApply, initialEditor.Error);
                await Capture(boundsDialog.Window, "15c-initial-bounds");
            }
            vm.ApplyLocalBounds(initialEditor, false);
            await vm.RunAnalysisAsync(); Require(vm.HasLocalAnalysisResult && !vm.HasError, vm.ErrorMessage);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            Require(vm.AnalysisRows.Count == 2 && vm.AnalysisRows.All(row => new[] { 60d, 150d }.Any(f => Math.Abs(f - row.FrequencyHz) < .25)), "Local teaching fit differs from truth");
            var localView = Descendants((FrameworkElement)window.Content).OfType<ModalAnalysisView>().Single();
            var localTable = (DataGrid)localView.FindName("ModesTable");
            localTable.CurrentCell = new(vm.AnalysisRows.Last(), localTable.Columns[1]);
            localTable.SelectedCells.Clear();
            localTable.SelectedCells.Add(new(vm.AnalysisRows.Last(), localTable.Columns[1]));
            localTable.SelectedCells.Add(new(vm.AnalysisRows.Last(), localTable.Columns[3]));
            await Shot("15a-local-parameters", (FrameworkElement)localView.FindName("ResultPanel"));
            vm.AnalysisMinimum = "25"; Require(vm.LocalFitPending, "Local draft notice missing");
            await Shot("15f-local-pending", (FrameworkElement)localView.FindName("LocalFitPendingNotice"));
            Require(vm.RestoreLocalFitSettings(false) && !vm.LocalFitPending, "Local recovery failed");
            vm.AnalysisMinimum = "bad"; Require(vm.AnalysisInputFeedbackIsBlocking && !vm.CanRunAnalysis, "Local input feedback missing");
            await Shot("15g-input-feedback", (FrameworkElement)localView.FindName("InputFeedback"));
            Require(vm.RestoreLocalFitSettings(false) && vm.AnalysisInputFeedback.Length == 0, "Local feedback did not clear");
            using (var link = new ManualWindowLifetime(new ModalComparisonWindow(new SingleComparisonModel(vm)) { Owner = window }))
            {
                System.Windows.Input.CommandManager.InvalidateRequerySuggested(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                await Capture(link.Window, "15b-local-linked");
            }
            var checkBounds = vm.CreateLocalBoundsEditor(false)!;
            checkBounds.Rows[0].MinimumHz = "59.9"; checkBounds.Rows[0].MaximumHz = "60.1";
            checkBounds.Rows[1].MinimumHz = "149.9"; checkBounds.Rows[1].MaximumHz = "150.1";
            vm.ApplyLocalBounds(checkBounds, false);
            await vm.RunAnalysisAsync(); Require(!vm.HasError, vm.ErrorMessage);
            var beforeAssessment = vm.MultiMode!.Fit;
            await vm.AssessMultiModeAsync(); Require(!vm.HasError, vm.ErrorMessage);
            Require(ReferenceEquals(beforeAssessment, vm.MultiMode!.Fit) && vm.MultiMode.Assessment!.IncompleteCount == 2,
                "Tight-bound assessment must retain the fitted result and report unavailable seed perturbations");
            var checks = (Expander)localView.FindName("LocalAssessmentPanel"); checks.IsExpanded = true;
            await Shot("15h-local-checks", checks);
            await new ResultExportWriter().WriteFileAsync(Path.Combine(answers, "02-局部扰动检查.csv"),
                ResultExport.Prepare(vm.CaptureProject(), new(ExportSource.JointFit, ExportContent.Stability, ExportFormat.Csv)), true);
            checks.IsExpanded = false;
            Require(await vm.OpenProjectAsync(Path.Combine(cases, "03-频响已准备.mtproj")), vm.ErrorMessage);
            vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced);
            vm.AdvancedIdentification = vm.ModalIdentificationMethods.Single(m => m.Method == ModalIdentificationMethod.Lscf);
            vm.AnalysisMinimum = "20"; vm.AnalysisMaximum = "220"; vm.AdvancedLowOrder = "4"; vm.AdvancedHighOrder = "16";
            await Shot("15-modal-settings");
            vm.AdvancedCandidateMaximum = "100";
            Require(!vm.CanRunAnalysis && vm.SingleScanInputError.Contains("候选阻尼"), "Invalid scan range allowed");
            var rangeView = Descendants((FrameworkElement)window.Content).OfType<ModalAnalysisView>().Single();
            await Shot("15e-scan-range", (FrameworkElement)rangeView.FindName("InitialCandidateRange"));
            vm.AdvancedCandidateMaximum = "40";
            Require(vm.CanRunAnalysis, vm.SingleScanInputError);

            await vm.ScanAdvancedAsync(); Require(vm.HasAdvancedScan, vm.ErrorMessage);
            var modal = Descendants((FrameworkElement)window.Content).OfType<ModalAnalysisView>().Single();
            await Shot("16-stability", (FrameworkElement)modal.FindName("StabilityPlot"));
            foreach (var row in vm.AdvancedRows) row.Included = false;
            foreach (var hz in new[] { 60d, 150d })
            {
                var row = vm.AdvancedRows.Where(r => r.Pole.Order >= 8).MinBy(r => Math.Abs(r.Pole.FrequencyHz - hz))!;
                Require(Math.Abs(row.Pole.FrequencyHz - hz) < .25, "Teaching scan missed mode " + hz);
                vm.ToggleSinglePole(row.Pole.Key);
            }
            await Shot("16b-selected-poles", (FrameworkElement)modal.FindName("StabilityPlot"));
            vm.AdvancedCandidate = vm.AdvancedRows.First(r => r.Included);
            var stabilityView = (OxyPlot.Wpf.PlotView)modal.FindName("StabilityPlot");
            await Shot("16d-stability-readout", stabilityView);
            await ShowStabilityTracker(window, stabilityView);
            await Shot("16d-stability-readout", stabilityView);
            ((OxyPlot.IPlotView)stabilityView).HideTracker();
            vm.AdvancedCandidate = vm.AdvancedRows.First(r => r.Included);
            vm.CandidateCurve = vm.Curves.Single(c => c.Kind == CurveKind.Phase);
            ((Button)modal.FindName("SingleCandidateEvidenceNavigation")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var candidatePlot = (OxyPlot.Wpf.PlotView)modal.FindName("SingleCandidatePlotView");
            await Shot("16c-candidate-readout", candidatePlot);
            await ShowDiagnosticTracker(window, candidatePlot);
            await Shot("16c-candidate-readout", candidatePlot);
            ((OxyPlot.IPlotView)candidatePlot).HideTracker();
            using (var chain = new ManualWindowLifetime(new SingleCandidateInspectorWindow(vm) { Owner = window }))
            {
                ((TabControl)chain.Window.FindName("InspectorTabs")).SelectedIndex = 1;
                await Capture(chain.Window, "16e-chain-trend");
                await ShowChainTrendTracker(chain.Window, (OxyPlot.Wpf.PlotView)chain.Window.FindName("TrendPlot"), "frequency");
                await Capture(chain.Window, "16e-chain-trend");
            }
            await vm.ReconstructAdvancedAsync(); Require(vm.HasAdvancedReconstruction, vm.ErrorMessage);
            await Shot("17-modal-parameters", (FrameworkElement)modal.FindName("CurrentParametersPanel"));
            ((TabItem)modal.FindName("SingleRefinementPanel")).IsSelected = true;
            await Shot("17b-complex-settings", (FrameworkElement)modal.FindName("RefinementWorkspace"));
            await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel); Require(vm.HasSingleRefinement, vm.ErrorMessage);
            ((Expander)modal.FindName("ComplexReviewDetails")).IsExpanded = true;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            var changes = (RefinementChangesTable)modal.FindName("SingleRefinementParameters");
            var changesGrid = (DataGrid)changes.FindName("Table");
            changesGrid.SelectedCells.Clear();
            changesGrid.SelectedCells.Add(new(changesGrid.Items[0], changesGrid.Columns[0]));
            changesGrid.SelectedCells.Add(new(changesGrid.Items[0], changesGrid.Columns[1]));
            await Shot("17c-complex-changes", changes);
            var reviewPlot=(OxyPlot.Wpf.PlotView)modal.FindName("SingleReviewPlotView");
            await Shot("17e-review-readout",reviewPlot);
            await ShowDiagnosticTracker(window,reviewPlot);
            await Shot("17e-review-readout",reviewPlot);
            ((OxyPlot.IPlotView)reviewPlot).HideTracker();
            ((Expander)modal.FindName("ComplexReviewDetails")).IsExpanded = false;
            var invalidRow = vm.ComplexBoundRows[1]; var validDamping = invalidRow.MaximumDampingPercent;
            invalidRow.MaximumDampingPercent = "100";
            var complexSettings = Descendants(modal).OfType<ComplexModalSettingsPanel>().Single();
            await Shot("17d-bound-errors", (FrameworkElement)complexSettings.FindName("SearchBounds"));
            Require(invalidRow.HasErrors && !vm.FitComplexModalCommand.CanExecute(null), "Invalid bound was not marked/blocked");
            invalidRow.MaximumDampingPercent = validDamping;
            ((TabItem)modal.FindName("RealDynamicsPanel")).IsSelected = true;
            await Shot("18-real-settings", (FrameworkElement)modal.FindName("RefinementWorkspace"));
            await vm.FitRealModalAsync(); Require(vm.HasRealModal, vm.ErrorMessage);
            await Shot("19-real-parameters", (FrameworkElement)modal.FindName("CurrentParametersPanel"));
            using (var link = new ManualWindowLifetime(new ModalComparisonWindow(new SingleComparisonModel(vm)) { Owner = window }))
            {
                System.Windows.Input.CommandManager.InvalidateRequerySuggested(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                await Capture(link.Window, "20-linked-curves");
                var rangeMinimum = (TextBox)link.Window.FindName("ViewMinimum");
                rangeMinimum.Text = "bad";
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Require(Validation.GetHasError(rangeMinimum) && !((Button)link.Window.FindName("ApplyViewRange")).IsEnabled, "Manual viewing range error was not marked");
                await Capture(link.Window, "20a-view-range-error");
                ((ModalComparisonWindow)link.Window).Model.ResetCommand.Execute(null);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Require(!Validation.GetHasError(rangeMinimum), "Reset left stale viewing range feedback");
            }
            Require(vm.PrepareCurrentDynamicsExport(), vm.ErrorMessage); await Shot("21-export");
            Require(await vm.ExportResultsAsync(Path.Combine(answers, "02-实模态参数.csv"), overwrite: true), vm.ErrorMessage);
            vm.SelectedExportContentKind = ExportContent.DynamicsComparison;
            Require(await vm.ExportResultsAsync(Path.Combine(answers, "02-拟合频响.csv"), overwrite: true), vm.ErrorMessage);
            var single = Path.Combine(answers, "02-单条模态完成.mtproj");
            Require(await vm.SaveProjectAsync(single), vm.ErrorMessage);
            var modes = vm.CurrentModalParameters.ToArray();
            Require(modes.Count() == 2 && modes.All(p => new[] { 60d, 150d }.Any(hz => Math.Abs(p.FrequencyHz - hz) < .25)), "Refined frequencies differ from truth.");
            reports.Add(new { Case = 2, Rate = 2048, Duration = 22, Segment = 8192, Resolution = .25, Hits = transfer.ImpactRows.Select(r => new { r.Candidate.TriggerSample, r.Candidate.Decision, r.Quality }), Modes = modes,
                Equivalent = vm.CurrentEquivalentParameters, TruthFrequency = new[] { 60, 150 }, TruthDamping = new[] { .02, .03 }, TruthZContribution = new[] { .8, .35 } });
            Require(await vm.OpenProjectAsync(single), vm.ErrorMessage);
            Require(vm.HasRealModal && vm.AdvancedModal!.CurrentResult == SingleModalResultKind.RealModal, "Saved single result differs.");

            Require(await vm.OpenProjectAsync(Path.Combine(cases, "03-频响已准备.mtproj")), vm.ErrorMessage);
            vm.SelectedTab = 7; vm.UseSharedAdvanced = true; vm.SharedMinimum = "20"; vm.SharedMaximum = "220";
            vm.SharedLowOrder = "4"; vm.SharedHighOrder = "16";
            foreach (var selection in vm.SharedSelections) selection.IsSelected = true;
            vm.SharedReferenceConfirmed = true; vm.CommonWorkflowStep = 0;
            await Shot("22-common-input");
            await vm.ScanSharedAdvancedAsync(); Require(vm.AdvancedSharedModal is not null, vm.ErrorMessage);
            vm.CommonWorkflowStep = 1;
            var sharedPanel = Descendants((FrameworkElement)window.Content).OfType<AdvancedSharedPanel>().Single();
            await Shot("23-common-stability", Descendants(sharedPanel).OfType<OxyPlot.Wpf.PlotView>().First());
            foreach (var row in vm.SharedAdvancedRows) row.Included = false;
            foreach (var hz in new[] { 60d, 150d })
                vm.ToggleSharedPole(vm.SharedAdvancedRows.Where(r => r.Pole.Order >= 8).MinBy(r => Math.Abs(r.Pole.FrequencyHz - hz))!.Pole.Key);
            await vm.ReconstructSharedAdvancedAsync(); Require(vm.HasCommonCurrent, vm.ErrorMessage);
            vm.CommonWorkflowStep = 2; await Shot("24-common-parameters");
            var common = Descendants((FrameworkElement)window.Content).OfType<CommonCurrentPanel>().Single();
            ((TabControl)common.FindName("ResultTabs")).SelectedIndex = 1;
            await Shot("25-common-fit", (FrameworkElement)common.FindName("Errors"));
            ((TabControl)common.FindName("ResultTabs")).SelectedIndex = 2; await Shot("26-common-components");
            Require(vm.PrepareCommonExport(), vm.ErrorMessage);
            Require(await vm.ExportResultsAsync(Path.Combine(answers, "03-共同模态参数.csv"), overwrite: true), vm.ErrorMessage);
            vm.SelectedTab = 7; vm.CommonWorkflowStep = 2;
            var realPanel = (Expander)sharedPanel.FindName("RealRefinementPanel"); realPanel.IsExpanded = true;
            await Shot("26a-common-real-settings", realPanel);
            await vm.RefineSharedRealAsync(); Require(vm.AdvancedSharedModal?.RealRefinement is not null, vm.ErrorMessage);
            realPanel.IsExpanded = false;
            ((TabControl)common.FindName("ResultTabs")).SelectedIndex = 0;
            await Shot("26b-common-real-results", (FrameworkElement)common.FindName("Parameters"));
            Require(vm.CommonModes.All(m => m.MassKg > 0), "Teaching shared driving-point masses missing.");
            Require(vm.PrepareCommonExport(), vm.ErrorMessage); await Shot("26c-common-real-export");
            Require(await vm.ExportResultsAsync(Path.Combine(answers, "03-共同实模态完整参数.csv"), overwrite: true), vm.ErrorMessage);
            vm.SelectedTab = 7; ((TabControl)common.FindName("ResultTabs")).SelectedIndex = 2;
            vm.CommonMode = vm.CommonModes[1]; await Shot("26d-common-real-shapes", (FrameworkElement)common.FindName("Components"));
            vm.ExportCommonShapesCommand.Execute(null);
            Require(vm.SelectedExportContentKind == ExportContent.CommonShapes, "Shape export navigation failed.");
            Require(await vm.ExportResultsAsync(Path.Combine(answers, "03-振型分量.csv"), overwrite: true), vm.ErrorMessage);
            var commonPath = Path.Combine(answers, "03-共同模态完成.mtproj");
            Require(await vm.SaveProjectAsync(commonPath), vm.ErrorMessage);
            Require(await vm.OpenProjectAsync(commonPath), vm.ErrorMessage); Require(vm.HasCommonCurrent, "Saved common result missing.");
            reports.Add(new { Case = 3, Modes = vm.CommonModes, Components = vm.CommonCurrent!.Components });

            await BuildManualMatrix(vm, window, matrixSignals, cases, answers, Shot, reports);

            vm.NewProject(); vm.SelectedTab = 9; await Shot("27-capture");
            vm.SignalCaptureMode = 1; await Shot("28-live-impacts");
            // This dialog is a UI example only. It never contacts a DAQ device or starts acquisition.
            var header = ManualHeader(true);
            var setup = header.Configuration!.Setup;
            var inputs = new[] { "Dev1/ai0", "Dev1/ai1", "Dev1/ai2", "Dev1/ai3" };
            var editor = new SignalSetupEditorModel(setup, inputs, inputs, iepeCurrentAmps: .0021, inputRangeVolts: 10, deviceStatus: "Dev1 · 通道配置教学示意（未连接设备）");
            using (var dialog = new ManualWindowLifetime(new SignalSetupWindow(editor)))
            {
                await Capture(dialog.Window, "29-channel-settings");
                ((FrameworkElement)dialog.Window.FindName("SensitivityValue")).BringIntoView();
                await Capture(dialog.Window, "30-sensor-settings");
                var name = (TextBox)dialog.Window.FindName("ChannelName"); var originalName = editor.SelectedChannel.Name;
                name.Text = ""; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                ((Button)dialog.Window.FindName("ApplyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Capture(dialog.Window, "29b-channel-error");
                Require(editor.SelectedChannel.HasErrors && ((TextBlock)dialog.Window.FindName("ValidationMessage")).Text.Length > 0, "Missing channel error guidance");
                name.Text = originalName; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Require(!editor.SelectedChannel.HasErrors && ((TextBlock)dialog.Window.FindName("ValidationMessage")).Text.Length == 0, "Corrected channel retained error");
                ((TabControl)dialog.Window.FindName("DetailTabs")).SelectedIndex = 1;
                ((ComboBox)dialog.Window.FindName("CatalogChannelSelector")).SelectedIndex = 1;
                ((ComboBox)dialog.Window.FindName("SensorCatalogSelector")).SelectedIndex = 0;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Require(editor.SelectedChannel == editor.Channels[1] && editor.CanMoveSensor, "Catalog target unavailable");
                await Capture(dialog.Window, "30b-sensor-catalog");
                ((Button)dialog.Window.FindName("MoveCatalogSensor")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Require(!editor.Channels[0].Calibration.UsesSensitivity && editor.Channels[1].Calibration.UsesSensitivity, "Sensor was not moved to selected target");
                editor.Snapshot(); editor.SnapshotCatalog(); // Validate the isolated draft without applying it to the user's project.
            }
            Require(hardware.Calls == 0, "Hardware was used.");
            Require(hashes.All(p => p.Value == Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p.Key)))), "Practice raw data changed.");
            Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            var relocation = Path.Combine(output, "relocation-check", Guid.NewGuid().ToString("N"));
            foreach (var file in Directory.EnumerateFiles(bundle, "*", SearchOption.AllDirectories).Where(p => Path.GetExtension(p) is ".mtproj" or ".mtsignal"))
            {
                var destination = Path.Combine(relocation, Path.GetRelativePath(bundle, file));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!); File.Copy(file, destination);
            }
            var relocatedProjects = new List<string>();
            var portable = new MainWindowViewModel(hardware);
            try
            {
                await portable.InitializeSignalWorkspaceAsync(Path.Combine(relocation, "workspace.json"));
                foreach (var project in Directory.EnumerateFiles(relocation, "*.mtproj", SearchOption.AllDirectories))
                {
                    Require(await portable.OpenProjectAsync(project), portable.ErrorMessage);
                    Require(portable.ProjectSignalRecords.Count >= 1 && portable.ProjectSignalRecords.All(r => r.FilePath.StartsWith(relocation + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)), "Relocated project still uses the original folder.");
                    foreach (var record in portable.ProjectSignalRecords.ToArray())
                    {
                        portable.SelectedProjectSignal = record; await portable.OpenProjectSignalAsync();
                        Require(portable.HasSignalRecording && !portable.HasError, portable.ErrorMessage);
                    }
                    relocatedProjects.Add(Path.GetRelativePath(relocation, project));
                }
            }
            finally { portable.DisposeSignals(); }
            Require(hardware.Calls == 0 && relocatedProjects.Count == 6, "Portability validation incomplete.");
            await File.WriteAllTextAsync(Path.Combine(output, "verification.json"), JsonSerializer.Serialize(new { Version = "0.79.20", Status = "passed", HardwareCalls = hardware.Calls, BindingErrors = errors.Messages, RawUnchanged = true, RelocatedProjects = relocatedProjects, Reports = reports, Navigation = navigation }, ManualJson));
            Console.WriteLine("Manual assets verified: " + bundle);
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }

        async Task Shot(string name, FrameworkElement? focus = null)
        {
            window.Width = 1280; window.Height = 900;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            if (name == "04b-time-detail")
            {
                await Task.Delay(300); // Let the real view's viewport debounce finish after layout.
                await vm.RefreshSignalViewportAsync(0, .1, 798);
                Require(vm.SignalTimePlot!.Title.Contains("原始样本"), "Teaching waveform captured before viewport loading finished.");
            }
            focus?.BringIntoView(); await Capture(window, name);
        }
        async Task Capture(Window target, string name)
        {
            int width = target is LocalModalBoundsWindow ? 780 : 1280, height = target is LocalModalBoundsWindow ? 430 : 900;
            target.Width = width; target.Height = height;
            var root = (FrameworkElement)target.Content;
            root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width * 2, height * 2, 192, 192, PixelFormats.Pbgra32);
            var background = new DrawingVisual(); using (var draw = background.RenderOpen()) draw.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            bitmap.Render(background); bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(Path.Combine(shots, name + ".png"))) encoder.Save(file);
            var offset = VisualTreeHelper.GetOffset(root);
            var nodes = Descendants(root).OfType<FrameworkElement>().Where(e => e.IsVisible && e.ActualWidth > 0 && e.ActualHeight > 0)
                .Select(e => { var r = e.TransformToAncestor(root).TransformBounds(new Rect(e.RenderSize)); return new { e.Name, Type = e.GetType().Name,
                    Text = e is TextBlock t ? t.Text : e is ContentControl c ? c.Content as string : e is TextBox b ? b.Text : "",
                    Automation = AutomationProperties.GetName(e), X = r.X + offset.X, Y = r.Y + offset.Y, W = r.Width, H = r.Height }; })
                .Where(e => e.Y >= 0 && e.Y < height && (e.Name.Length > 0 || e.Automation.Length > 0 || !string.IsNullOrEmpty(e.Text))).ToArray();
            await File.WriteAllTextAsync(Path.Combine(shots, name + ".json"), JsonSerializer.Serialize(nodes, ManualJson));
            Console.WriteLine("Captured " + name);
        }
    }
    private static readonly JsonSerializerOptions ManualJson = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private sealed class ManualWindowLifetime : IDisposable
    {
        public Window Window { get; }
        public ManualWindowLifetime(Window window) { Window = window; PrepareOffscreen(window); window.Show(); }
        public void Dispose() { Window.DataContext = null; Window.Close(); }
    }
    private static SignalHeader ManualHeader(bool impacts, int? reference = null)
    {
        var names = reference is { } r ? new[] { r == 0 ? "练习力锤 X" : "练习力锤 Y", "响应 X", "响应 Y" } : impacts ? new[] { "练习力锤", "响应 X", "响应 Y", "响应 Z" } : new[] { "双频加速度", "电压信号" };
        var channels = names.Select((name, i) => new SignalChannel(name, "practice/ai" + i, "V", "DC", 10, 0)).ToArray();
        var setup = new SignalSetup(ManualId($"setup-{impacts}-{reference}"), 1, channels.Select((c, i) => new SignalChannelSetup(ManualId($"channel-{impacts}-{reference}-{i}"), c.Name,
            impacts ? "P1" : "S" + (i + 1), i == 0 && reference is { } axis ? axis == 0 ? MeasurementDirection.PositiveX : MeasurementDirection.PositiveY : impacts && i == 1 ? MeasurementDirection.PositiveX : impacts && i == 2 ? MeasurementDirection.PositiveY : MeasurementDirection.PositiveZ,
            impacts ? i == 0 ? SignalChannelRole.Reference : SignalChannelRole.Response : SignalChannelRole.General,
            !impacts && i == 1 ? null : new SignalSensorSnapshot(ManualId($"sensor-{impacts}-{(impacts && i > 0 ? 1 : 0)}"), ManualId($"component-{impacts}-{i}"), impacts && i > 0 ? "练习三轴加速度计" : c.Name, "教学解析模型", "PRACTICE", impacts && i > 0 ? new[] { "", "X", "Y", "Z" }[i] : "单轴", 1,
                impacts && i == 0 ? new(SignalSensorKind.Force, 10, SignalSensitivityUnit.MillivoltsPerNewton, SignalOutputUnit.Newton) :
                new(SignalSensorKind.Acceleration, 10, SignalSensitivityUnit.MillivoltsPerAcceleration, SignalOutputUnit.MetresPerSecondSquared)), c.PhysicalChannel)).ToArray());
        return new SignalHeader(ManualId($"record-{impacts}-{reference}"), new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero), SignalOrigin.Simulation,
            "教学练习数据（解析生成，非实测）", "PRACTICE-0782", 2048, 2048, channels).WithSetup(setup);
    }
    private static Guid ManualId(string key) => new(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("manual-0.79.20-" + key)).AsSpan(0, 16));
    private static async Task<string> ManualSignal(string path, bool impacts, int? reference = null)
    {
        if (File.Exists(path)) File.Delete(path); // Only the fixed generated file, never user input.
        var header = ManualHeader(impacts, reference); var count = 2048 * (impacts ? 22 : 12);
        var values = Enumerable.Range(0, header.Channels.Count).Select(_ => new double[count]).ToArray();
        if (!impacts)
        {
            for (var i = 0; i < count; i++)
            {
                var t = i / 2048d;
                values[0][i] = .01 * (.3 + 2 * Math.Sin(2 * Math.PI * 50 * t) + Math.Sin(2 * Math.PI * 120 * t));
                values[1][i] = .2 * Math.Sin(2 * Math.PI * 80 * t) + (t >= 8 ? .1 * Math.Sin(2 * Math.PI * 180 * t) : 0);
            }
        }
        else
        {
            const int n = 8192, pre = 128;
            double[][] gains = [[.25, -.12], [-.18, .22], [.8, .35]];
            if (reference is { } drive)
            {
                double[][] shapes = [[1, .4], [-.5, 1]];
                gains = Enumerable.Range(0, 2).Select(c => Enumerable.Range(0, 2).Select(m => shapes[m][c] * shapes[m][drive] / (m == 0 ? 2 : 4)).ToArray()).ToArray();
            }
            foreach (var (second, amplitude) in new[] { (4, 40d), (10, 35d), (16, 45d) })
            {
                var force = new Complex[n];
                for (var i = 0; i < 8; i++) force[pre + i] = amplitude * Math.Sin(Math.PI * (i + 1) / 9);
                for (var i = 0; i < n; i++) values[0][second * 2048 - pre + i] += force[i].Real * .01;
                Fourier.Forward(force, FourierOptions.Matlab);
                for (var c = 0; c < gains.Length; c++)
                {
                    var response = new Complex[n];
                    for (var k = 1; k < n / 2; k++)
                    {
                        var s = new Complex(0, 2 * Math.PI * k * 2048d / n); var h = Complex.Zero;
                        for (var m = 0; m < 2; m++)
                        { var w = 2 * Math.PI * (m == 0 ? 60 : 150); var z = m == 0 ? .02 : .03; h += gains[c][m] / (s * s + 2 * z * w * s + w * w); }
                        response[k] = s * s * h * force[k]; response[n - k] = Complex.Conjugate(response[k]);
                    }
                    Fourier.Inverse(response, FourierOptions.Matlab);
                    for (var i = 0; i < n; i++) values[c + 1][second * 2048 - pre + i] += response[i].Real * .01;
                }
            }
        }
        await using var writer = await SignalFileWriter.CreateAsync(path, header);
        for (var start = 0; start < count; start += 4096)
            await writer.AppendAsync(new RawVoltageBlock(start, values.Length, Enumerable.Range(start, Math.Min(4096, count - start)).SelectMany(i => values.Select(c => c[i]))));
        await writer.CompleteAsync(new(count, header.StartedUtc.AddSeconds(count / 2048d), SignalCompletion.Stopped, "教学练习数据；未使用采集设备"));
        return path;
    }
}
