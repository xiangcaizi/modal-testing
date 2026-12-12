using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Acquisition;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Formats;
using ModalTesting.Core.Models;
using ModalTesting.TestSupport;
using ModalTesting.Desktop.Reporting;

// Run from the repository root. Renders actual WPF controls offscreen; never closes or operates user windows.
internal static partial class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            try
            {
                if (args.Contains("--chain-trend"))
                { await ValidateChainTrendReadouts(); app.Shutdown(0); return; }
                if (args.Contains("--region-spectrum"))
                { await ValidateRegionSpectrumView(); app.Shutdown(0); return; }
                if (args.Contains("--stability-readouts"))
                { await ValidateStabilityReadouts(); app.Shutdown(0); return; }
                if (args.Contains("--signal-axis-precision"))
                { await ValidateSignalAxisPrecision(); app.Shutdown(0); return; }
                if (args.Contains("--transfer-empty"))
                { await ValidateTransferEmpty(); app.Shutdown(0); return; }
                if (args.Contains("--impact-readout"))
                { await ValidateImpactReadout(); app.Shutdown(0); return; }
                if (args.Contains("--h1-band-statistics"))
                { await ValidateH1BandStatistics(); app.Shutdown(0); return; }
                if (args.Contains("--h1-tracker"))
                { await ValidateH1Tracker(); app.Shutdown(0); return; }
                if (args.Contains("--h1-processing"))
                { await ValidateH1Processing(); app.Shutdown(0); return; }
                if (args.Contains("--modal-selection-ui"))
                { await ValidateModalSelectionInteractions(); app.Shutdown(0); return; }
                if (args.Contains("--identification-feedback"))
                { await ValidateIdentificationFeedback(); app.Shutdown(0); return; }
                if (args.Contains("--initial-identification"))
                { await ValidateInitialIdentification(); app.Shutdown(0); return; }
                if (args.Contains("--diagnostic-readouts"))
                { await ValidateDiagnosticReadouts(); app.Shutdown(0); return; }
                if (args.Contains("--user-manual"))
                { await BuildUserManualAssets(); app.Shutdown(0); return; }
                if (args.Contains("--modal-defaults-feedback"))
                { await ValidateModalDefaultsFeedback(); app.Shutdown(0); return; }
                if (args.Contains("--common-current"))
                { await ValidateCommonCurrent(); app.Shutdown(0); return; }
                if (args.Contains("--frequency-viewport"))
                { await ValidateFrequencyViewport(); app.Shutdown(0); return; }
                if (args.Contains("--plot-reset-availability"))
                { await ValidatePlotResetAvailability(); app.Shutdown(0); return; }
                if (args.Contains("--transfer-band-focus"))
                { await ValidateTransferBandFocus(); app.Shutdown(0); return; }
                if (args.Contains("--transfer-gesture-viewport"))
                { await ValidateTransferViewportGesture(); app.Shutdown(0); return; }
                if (args.Contains("--cmp-tables"))
                { await ValidateCmpTables(); app.Shutdown(0); return; }
                if (args.Contains("--signal-result-tables"))
                { await ValidateSignalResultTables(); app.Shutdown(0); return; }
                if (args.Contains("--signal-spectrum-viewport"))
                { await ValidateSignalSpectrumViewport(); app.Shutdown(0); return; }
                if (args.Contains("--signal-peak-navigation"))
                { await ValidateSignalPeakNavigation(); app.Shutdown(0); return; }
                if (args.Contains("--signal-plot-navigation"))
                { await ValidateSignalPlotNavigation(); app.Shutdown(0); return; }
                if (args.Contains("--signal-time-gesture"))
                { await ValidateSignalTimeGesture(); app.Shutdown(0); return; }
                if (args.Contains("--signal-output"))
                { await ValidateSignalOutput(); app.Shutdown(0); return; }
                if (args.Contains("--review-feedback"))
                { await ValidateSignalReviewFeedback(); app.Shutdown(0); return; }
                if (args.Contains("--signal-input-consistency"))
                { await ValidateSignalInputConsistency(); app.Shutdown(0); return; }
                if (args.Contains("--impact-waveform-context"))
                { await ValidateImpactWaveformContext(); app.Shutdown(0); return; }
                if (args.Contains("--capture-input-consistency"))
                { await ValidateCaptureInputConsistency(); app.Shutdown(0); return; }
                if (args.Contains("--ni-capabilities"))
                { await ValidateDeviceCapabilities(); app.Shutdown(0); return; }
                if (args.Contains("--capture-lifecycle"))
                { await ValidateCaptureLifecycleFeedback(); app.Shutdown(0); return; }
                if (args.Contains("--capture-automatic-stop"))
                { await ValidateCaptureAutomaticStop(); app.Shutdown(0); return; }
                if (args.Contains("--capture-preview-context"))
                { await ValidateCapturePreviewContext(); app.Shutdown(0); return; }
                if (args.Contains("--device-setup-consistency"))
                { await ValidateDeviceSetupConsistency(); app.Shutdown(0); return; }
                if (args.Contains("--signal-type-switch"))
                { await ValidateSignalTypeSwitch(); app.Shutdown(0); return; }
                if (args.Contains("--sensor-retention"))
                { await ValidateSensorRetention(); app.Shutdown(0); return; }
                if (args.Contains("--sensor-target"))
                { await ValidateSensorTarget(); app.Shutdown(0); return; }
                if (args.Contains("--transfer-interaction"))
                { await ValidateSignalTransferInteractions(); app.Shutdown(0); return; }
                if (args.Contains("--single-frf"))
                { await ValidateSingleFrf(); app.Shutdown(0); return; }
                if (args.Contains("--matrix-dynamics"))
                { await ValidateMatrixDynamics(); app.Shutdown(0); return; }
                if (args.Contains("--dynamics-export"))
                { await ValidateDynamicsExport(args.ElementAtOrDefault(Array.IndexOf(args,"--dynamics-export")+1) ?? throw new ArgumentException("Pass a saved project path."),args.Contains("--fit-real")); app.Shutdown(0); return; }
                if (args.Contains("--measurement-workflow"))
                { await ValidateMeasurementWorkflow(); app.Shutdown(0); return; }
                if (args.Contains("--live-impacts"))
                { await ValidateLiveImpacts(args.ElementAtOrDefault(Array.IndexOf(args, "--live-impacts") + 1)); app.Shutdown(0); return; }
                if (args.Contains("--live-impact-replacement"))
                { await ValidateLiveImpactReplacement(); app.Shutdown(0); return; }
                if (args.Contains("--iepe-diagnostics-ui"))
                { await ValidateIepeDiagnosticsUi(); app.Shutdown(0); return; }
                if (args.Contains("--iepe-hardware-check"))
                { await CheckIepeHardware(args.ElementAtOrDefault(Array.IndexOf(args,"--iepe-hardware-check")+1) ?? throw new ArgumentException("Pass the saved hardware recording matching current wiring.")); app.Shutdown(0); return; }
                if (args.Contains("--single-duplicates-ui"))
                { await ValidateSingleDuplicateUi(); app.Shutdown(0); return; }
                if (args.Contains("--candidate-gap-study"))
                { await ValidateCandidateGapStudy(args.ElementAtOrDefault(Array.IndexOf(args,"--candidate-gap-study")+1) ?? throw new ArgumentException("Pass the frozen VF report path.")); app.Shutdown(0); return; }
                if (args.Contains("--vector-fit-study"))
                { await ValidateVectorFitStudy(args.ElementAtOrDefault(Array.IndexOf(args,"--vector-fit-study")+1) ?? throw new ArgumentException("Pass the frozen repeatability report path.")); app.Shutdown(0); return; }
                if (args.Contains("--repeatability-study"))
                { await ValidateRepeatabilityStudy(); app.Shutdown(0); return; }
                if (args.Contains("--weighted-scan-study"))
                { await ValidateWeightedScanStudy(); app.Shutdown(0); return; }
                if (args.Contains("--iterated-scan-study"))
                { await ValidateIteratedScanStudy(); app.Shutdown(0); return; }
                if (args.Contains("--weak-mode-study"))
                { await ValidateWeakModeStudy(); app.Shutdown(0); return; }
                if (args.Contains("--single-policy-audit"))
                {
                    var index = Array.IndexOf(args, "--single-policy-audit") + 1;
                    if (index >= args.Length) throw new ArgumentException("请在 --single-policy-audit 后提供完整弱模态报告路径。");
                    await ValidateSinglePolicyAudit(args[index]); app.Shutdown(0); return;
                }
                if (args.Contains("--modal-input-ui"))
                { await ValidateModalInputUi(); app.Shutdown(0); return; }
                if (args.Contains("--single-representatives"))
                { await ValidateSingleRepresentatives(); app.Shutdown(0); return; }
                if (args.Contains("--single-chain-ui"))
                { await ValidateSingleChainUi(); app.Shutdown(0); return; }
                if (args.Contains("--single-versions-ui"))
                { await ValidateSingleVersionsUi(); app.Shutdown(0); return; }
                if (args.Contains("--single-candidates-holdout"))
                { await ValidateSingleCandidates(true); app.Shutdown(0); return; }
                if (args.Contains("--single-candidates"))
                { await ValidateSingleCandidates(); app.Shutdown(0); return; }
                if (args.Contains("--single-candidates-ui"))
                { await ValidateSingleCandidatesUi(); app.Shutdown(0); return; }
                if (args.Contains("--single-refinement"))
                { await ValidateSingleRefinement(); app.Shutdown(0); return; }
                if (args.Contains("--single-refinement-ui"))
                { await ValidateSingleRefinementUi(); app.Shutdown(0); return; }
                if (args.Contains("--refinement-independent"))
                { await ValidateRefinementIndependent(); app.Shutdown(0); return; }
                if (args.Contains("--shared-candidate-review"))
                { await ValidateSharedCandidateReview(); app.Shutdown(0); return; }
                if (args.Contains("--shared-candidate-review-ui"))
                { await ValidateSharedCandidateReviewUi(); app.Shutdown(0); return; }
                if (args.Contains("--shared-refinement"))
                { await ValidateSharedRefinement(); app.Shutdown(0); return; }
                if (args.Contains("--shared-refinement-ui"))
                { await ValidateSharedRefinementUi(); app.Shutdown(0); return; }
                if (args.Contains("--polyreference-groups"))
                { await ValidatePolyreferenceGroups(); app.Shutdown(0); return; }
                if (args.Contains("--polyreference-ui"))
                { await ValidatePolyreferenceUi(); app.Shutdown(0); return; }
                if (args.Contains("--polyreference"))
                { await ValidatePolyreference(); app.Shutdown(0); return; }
                if (args.Contains("--cmif"))
                { await ValidateCmif(); app.Shutdown(0); return; }
                if (args.Contains("--advanced-shared"))
                { await ValidateAdvancedShared(); app.Shutdown(0); return; }
                if (args.Contains("--advanced-modal"))
                { await ValidateAdvancedModal(); app.Shutdown(0); return; }
                if (args.Contains("--signal-background"))
                { await ValidateSignalBackground(); app.Shutdown(0); return; }
                if (args.Contains("--separated-workflows"))
                { await ValidateSeparatedWorkflows(); app.Shutdown(0); return; }
                if (args.Contains("--measurement-deletion"))
                { await ValidateMeasurementDeletion(); app.Shutdown(0); return; }
                if (args.Length == 2 && args[0] == "--unified-workbench")
                { await ValidateUnifiedWorkbench(Path.GetFullPath(args[1])); app.Shutdown(0); return; }
                if (args.Contains("--signal-impacts"))
                { await ValidateSignalImpacts(); app.Shutdown(0); return; }
                if (args.Contains("--signal-transfer"))
                { await ValidateSignalTransfer(); app.Shutdown(0); return; }
                if (args.Contains("--sensor-catalog"))
                {
                    await ValidateSensorCatalog(); app.Shutdown(0); return;
                }
                if (args.Contains("--project-signals"))
                {
                    await ValidateProjectSignals(); app.Shutdown(0); return;
                }
                if (args.Contains("--signal-multichannel"))
                {
                    await ValidateSignalMultichannel(); app.Shutdown(0); return;
                }
                if (args.Contains("--signal-setup"))
                {
                    await ValidateSignalSetup(); app.Shutdown(0); return;
                }
                if (args.Contains("--workspace-context"))
                {
                    await ValidateWorkspaceContext();
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--signal-ui"))
                {
                    await ValidateSignalWorkbench();
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--signal-soak"))
                {
                    var option = Array.IndexOf(args, "--soak-seconds");
                    var seconds = option < 0 ? 1800 : int.Parse(args[option + 1], System.Globalization.CultureInfo.InvariantCulture);
                    if (seconds is < 10 or > 3600) throw new ArgumentOutOfRangeException(nameof(seconds), "Use 10—3600 seconds; release endurance validation requires at least 1800.");
                    await ValidateSignalSoak(seconds);
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--signal-bands"))
                {
                    await ValidateSignalBands();
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--signal-regions"))
                {
                    await ValidateSignalRegions();
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--signal-capture"))
                {
                    await ValidateSignalCaptureHealth();
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--signal-readings"))
                {
                    await ValidateSignalReadings();
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--signal-workspace"))
                {
                    await ValidateSignalWorkspace();
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--signal-inspection"))
                {
                    await ValidateSignalInspection();
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--signal-calibration"))
                {
                    await ValidateSignalCalibration();
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--signals"))
                {
                    await ValidateSignals();
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--ui-round2"))
                {
                    await ValidateInstrumentPages();
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--ui"))
                {
                    await ValidateWorkbench();
                    app.Shutdown(0);
                    return;
                }
                Directory.CreateDirectory("artifacts/validation/assistant"); var report = new List<object>();
                await ValidateSingleModes(report);
                await ValidateMeasurements(report);
                await ValidateSharedModes(report);
                await ValidateStructure(report);
                await ValidateReports(report);
                foreach (var file in new[] { "overlapping-modes.frf", "joint-noisy.frf", "joint-four.frf" })
                {
                    var vm = new MainWindowViewModel(); await vm.ImportAsync(Path.GetFullPath("data/fixtures/synthetic/" + file), _ => null);
                    vm.AnalysisMethod = vm.AnalysisMethods[1]; await vm.RunAnalysisAsync(automatic: true); await SaveVerifyAndRender(vm, file, report);
                }
                var simulation = new MainWindowViewModel(); simulation.SetFixtureScenario(SimulationScenario.TwoModes);
                simulation.Setup.SampleRate = "16384"; simulation.Setup.SampleCount = "32768";
                await simulation.CaptureFixtureAsync(false); simulation.AcceptImpactCommand.Execute(null);
                await simulation.CaptureFixtureAsync(false); simulation.AcceptImpactCommand.Execute(null); await simulation.ComputeSpectraAsync();
                simulation.OpenSpectralAnalysisCommand.Execute(null); simulation.AnalysisMethod = simulation.AnalysisMethods[1];
                simulation.AnalysisMinimum = "90"; simulation.AnalysisMaximum = "210";
                await simulation.RunAnalysisAsync(automatic: true); await SaveVerifyAndRender(simulation, "time-domain", report);
                var close = new MainWindowViewModel(); await close.ImportAsync(Path.GetFullPath("data/fixtures/synthetic/joint-close.frf"), _ => null);
                close.AnalysisMethod = close.AnalysisMethods[1]; await close.RunAnalysisAsync(automatic: true);
                if (!close.HasError || close.MultiMode is not null) throw new InvalidOperationException("Unresolved peak unexpectedly accepted.");
                report.Add(new { Sample = "joint-close.frf", ExpectedRefusal = close.ErrorMessage });
                await File.WriteAllTextAsync("artifacts/validation/assistant/report.json", JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
                Console.WriteLine("Offline workflow and WPF rendering completed: artifacts/validation/assistant/"); app.Shutdown(0);
            }
            catch (Exception error) { Console.Error.WriteLine(error); app.Shutdown(1); }
        };
        app.Run();
    }

    private static async Task ValidateReports(List<object> evidence)
    {
        var directory = Path.GetFullPath("artifacts/validation/reports"); Directory.CreateDirectory(directory);
        var model = new MainWindowViewModel();
        if (!await model.OpenProjectAsync(Path.GetFullPath("artifacts/validation/structure/five-point-animation.mtproj"))) throw new InvalidOperationException(model.ErrorMessage);
        model.SelectedExportSource = model.ExportSources.Single(s => s.Kind == ExportSource.SharedModes);
        model.SharedMinimum = "未提交草稿不进入报告";
        var prepared = await model.PrepareReportAsync() ?? throw new InvalidOperationException(model.ErrorMessage);
        await Save("five-point", prepared);
        await Render(model, Path.Combine(directory, "export-entry.png"), 940, 680, 0, exportPage: true);
        var window = new ReportPreviewWindow(prepared);
        window.Measure(new Size(1020, 860)); window.Arrange(new Rect(0, 0, 1020, 860)); window.UpdateLayout();
        // Render the preview content offscreen without opening a native window.
        var content = (FrameworkElement)window.Content; content.Measure(new Size(1000, 820)); content.Arrange(new Rect(0, 0, 1000, 820)); content.UpdateLayout();
        var bitmap = new RenderTargetBitmap(1000, 820, 96, 96, PixelFormats.Pbgra32); bitmap.Render(content);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var file = File.Create(Path.Combine(directory, "preview-window.png"))) encoder.Save(file);
        window.Close();
        foreach (var (name, source, path) in new[] {
            ("imported-single", ExportSource.ImportedFit, "assistant/unified-imported-single.mtproj"),
            ("impact-single", ExportSource.ImpactFit, "assistant/unified-impact-single.mtproj"),
            ("raw-frf", ExportSource.ImportedFrf, "assistant/unified-imported-single.mtproj"),
            ("raw-h1", ExportSource.ImpactH1, "assistant/unified-impact-single.mtproj") })
        {
            var vm = new MainWindowViewModel(); if (!await vm.OpenProjectAsync(Path.GetFullPath("artifacts/validation/" + path))) throw new InvalidOperationException(vm.ErrorMessage);
            vm.SelectedExportSource = vm.ExportSources.Single(s => s.Kind == source);
            await Save(name, await vm.PrepareReportAsync() ?? throw new InvalidOperationException(vm.ErrorMessage));
        }
        var incorrect = SharedModalFixture.Create(wrongPhase: true);
        await Save("high-residual", await ReportRenderer.BuildAsync(AnalysisReport.Prepare(new(incorrect, incorrect[0].Definition.Id, sharedModal: SharedModalFixture.Exact(incorrect)), ExportSource.SharedModes, "相位不一致示例", "验证数据", "0.17.0")));
        await Save("joint-h1", await ReportRenderer.BuildAsync(AnalysisReport.Prepare(AnalyticSpectrum.AssessedProject(true), ExportSource.JointFit, "H1 与扰动检查示例", "验证数据", "0.17.0")));
        var twoImpacts = new MainWindowViewModel();
        for (var i = 0; i < 2; i++) { await twoImpacts.CaptureFixtureAsync(false); twoImpacts.AcceptImpactCommand.Execute(null); }
        await twoImpacts.ComputeSpectraAsync(); twoImpacts.SelectedExportSource = twoImpacts.ExportSources.Single(s => s.Kind == ExportSource.ImpactH1);
        await Save("averaged-h1", await twoImpacts.PrepareReportAsync() ?? throw new InvalidOperationException(twoImpacts.ErrorMessage));
        async Task Save(string name, PreparedReport report)
        {
            await PreparedReport.WriteFileAsync(Path.Combine(directory, name + ".pdf"), report.Pdf, ".pdf", true);
            await PreparedReport.WriteFileAsync(Path.Combine(directory, name + "-figures.zip"), report.CreateFigureArchive(), ".zip", true);
            for (var i = 0; i < report.Pages.Count; i++) await File.WriteAllBytesAsync(Path.Combine(directory, $"{name}-preview-{i + 1:00}.png"), report.Pages[i]);
            evidence.Add(new { Report = name, report.Snapshot.Id, report.Snapshot.InputFingerprint, Pages = report.Pages.Count, Figures = report.Figures.Count, report.Notes, report.Snapshot.Warnings });
        }
    }

    private static async Task ValidateSharedModes(List<object> report)
    {
        var directory = Path.GetFullPath("artifacts/validation/shared-modal"); Directory.CreateDirectory(directory);
        var items = SharedModalFixture.Create();
        var path = Path.Combine(directory, "five-point-shared.mtproj");
        await new ModalTesting.Storage.Projects.ProjectStore().SaveFileAsync(path, new(items, items[2].Definition.Id));
        var model = new MainWindowViewModel();
        if (!await model.OpenProjectAsync(path)) throw new InvalidOperationException(model.ErrorMessage);
        model.SharedReferenceConfirmed = true; await model.FitSharedAsync();
        if (model.HasError || model.SharedModal is null) throw new InvalidOperationException(model.ErrorMessage);
        if (!await model.SaveProjectAsync(path)) throw new InvalidOperationException(model.ErrorMessage);
        var copy = new MainWindowViewModel();
        if (!await copy.OpenProjectAsync(path) || copy.SharedModal!.Input.Fingerprint != model.SharedModal.Input.Fingerprint)
            throw new InvalidOperationException("Shared modal restore mismatch.");
        var r = copy.SharedModal!;
        for (var j = 0; j < 2; j++)
        {
            if (Math.Abs(r.Modes[j].FrequencyHz - SharedModalFixture.Frequencies[j]) > .001 || Math.Abs(r.Modes[j].DampingRatio - SharedModalFixture.Damping[j]) > 1e-5)
                throw new InvalidOperationException("Common pole mismatch.");
            for (var i = 0; i < 5; i++) if (Math.Abs(r.Shapes[j].Components[i] - SharedModalFixture.Shape(i, j)) > 1e-4)
                throw new InvalidOperationException("Relative shape mismatch.");
        }
        copy.ExportSharedCommand.Execute(null);
        foreach (var content in copy.ExportContents.ToArray())
        { copy.SelectedExportContent = content; if (!await copy.ExportResultsAsync(Path.Combine(directory, content.Kind + ".csv"), true)) throw new InvalidOperationException(copy.ErrorMessage); }
        await Render(copy, Path.Combine(directory, "shared-top.png"), 1200, 1000, 0, sharedPage: true);
        copy.SelectedSharedMode = copy.SharedModes[1];
        await Render(copy, Path.Combine(directory, "shared-shape.png"), 1200, 1000, 560, sharedPage: true);
        await Render(copy, Path.Combine(directory, "shared-compact.png"), 940, 680, 0, sharedPage: true);
        await Render(copy, Path.Combine(directory, "shared-reconstruction.png"), 940, 680, 1400, sharedPage: true);
        var evidence = new { FrequenciesHz = r.Modes.Select(m => m.FrequencyHz), DampingRatios = r.Modes.Select(m => m.DampingRatio),
            RelativeShapes = r.Shapes.Select(s => s.Components), r.RelativeErrorPercent, r.Input.Fingerprint, SaveReopenVerified = true,
            Fixture = "independent analytic modal matrix; real coefficients, P3 negative Z; no hardware/FFT validation" };
        await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(evidence, new JsonSerializerOptions { WriteIndented = true }));
        report.Add(new { Sample = "shared-five-point", Evidence = evidence });
    }

    private static async Task ValidateStructure(List<object> report)
    {
        var directory = Path.GetFullPath("artifacts/validation/structure"); Directory.CreateDirectory(directory);
        var model = new MainWindowViewModel();
        if (!await model.OpenProjectAsync(Path.GetFullPath("artifacts/validation/shared-modal/five-point-shared.mtproj"))) throw new InvalidOperationException(model.ErrorMessage);
        var fingerprint = model.SharedModal!.Input.Fingerprint;
        for (var i = 0; i < 4; i++)
        { model.StructureStart = model.StructurePoints[i]; model.StructureEnd = model.StructurePoints[i + 1]; if (!model.AddStructureEdge()) throw new InvalidOperationException(model.ErrorMessage); }
        var path = Path.Combine(directory, "five-point-animation.mtproj");
        if (!await model.SaveProjectAsync(path)) throw new InvalidOperationException(model.ErrorMessage);
        var copy = new MainWindowViewModel();
        if (!await copy.OpenProjectAsync(path) || copy.StructurePlaying || copy.Structure.Edges.Count != 4 || copy.SharedModal!.Input.Fingerprint != fingerprint)
            throw new InvalidOperationException("Structure restore mismatch.");
        copy.SelectedSharedMode = copy.SharedModes[1];
        var scene = copy.StructureScene ?? throw new InvalidOperationException(copy.StructureNotice);
        var frames = new List<object>();
        foreach (var phase in new[] { 0, 90, 180, 270 })
        {
            copy.StructurePhase = phase;
            frames.Add(new { Phase = phase, Positions = scene.Frame(phase, copy.StructureAmplitude / 100) });
            await Render(copy, Path.Combine(directory, $"phase-{phase}.png"), 1200, 1000, 0, structurePage: true);
        }
        copy.StructureView = copy.StructureViews.Single(v => v.Kind == StructureProjection.XZ); copy.StructurePhase = 0;
        await Render(copy, Path.Combine(directory, "structure-xz.png"), 1200, 1000, 0, structurePage: true);
        await Render(copy, Path.Combine(directory, "structure-compact.png"), 940, 680, 370, structurePage: true);
        copy.StructureEditorExpanded = true;
        await Render(copy, Path.Combine(directory, "structure-editor.png"), 940, 680, 0, structurePage: true);
        var evidence = new { Format = "structure-display-check-v1", scene.ModeNumber, scene.Axis, scene.Span, AmplitudeFraction = .15,
            Nodes = scene.Nodes, Edges = copy.Structure.Edges, Frames = frames, SaveReopenVerified = true, UnchangedModalFingerprint = fingerprint,
            Note = "Display scale and slow animation only; no physical displacement or unmeasured directions inferred." };
        await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(evidence, new JsonSerializerOptions { WriteIndented = true }));
        report.Add(new { Sample = "structure-animation", Evidence = evidence });
    }

    private static async Task ValidateMeasurements(List<object> report)
    {
        var directory = Path.GetFullPath("artifacts/validation/multi-point"); Directory.CreateDirectory(directory);
        var vm = new MainWindowViewModel(); var ids = new List<Guid>();
        for (var point = 0; point < 5; point++)
        {
            await vm.ImportAsync(await MultiPointFixture.WriteAsync(directory, point), _ => null);
            if (vm.HasError || vm.Measurements.Count != point + 1) throw new InvalidOperationException(vm.ErrorMessage);
            var d = MultiPointFixture.Definition(point, vm.CurrentMeasurement!.Id); ids.Add(d.Id);
            var setup = vm.MeasurementSetup; setup.Name = d.Name; setup.ResponsePoint = d.Response.Code; setup.ResponseDirection = d.Response.Direction;
            setup.ResponseX = d.Response.XMetres!.Value.ToString("G17", System.Globalization.CultureInfo.InvariantCulture); setup.ResponseY = "0"; setup.ResponseZ = "0";
            setup.ExcitationPoint = "F1"; setup.ExcitationDirection = MeasurementDirection.PositiveZ;
            setup.ExcitationX = "0"; setup.ExcitationY = "0"; setup.ExcitationZ = "0";
            if (!vm.ApplyMeasurement()) throw new InvalidOperationException(vm.ErrorMessage);
            vm.AnalysisMethod = vm.AnalysisMethods[1]; vm.AnalysisMinimum = "95"; vm.AnalysisMaximum = "205"; vm.AnalysisSeeds = "120, 175";
            await vm.RunAnalysisAsync();
            if (vm.HasError || vm.AnalysisRows.Count != 2) throw new InvalidOperationException(vm.ErrorMessage);
            for (var mode = 0; mode < 2; mode++)
                if (Math.Abs(vm.MultiMode!.Fit.Modes[mode].StaticCompliance / MultiPointFixture.Compliance(point, mode) - 1) > 1e-4)
                    throw new InvalidOperationException("Point/sign/compliance mismatch.");
        }
        vm.SelectedMeasurement = vm.Measurements[2];
        var projectPath = Path.Combine(directory, "five-point-example.mtproj");
        if (!await vm.SaveProjectAsync(projectPath)) throw new InvalidOperationException(vm.ErrorMessage);
        var copy = new MainWindowViewModel();
        if (!await copy.OpenProjectAsync(projectPath) || copy.CurrentMeasurement!.Id != ids[2]) throw new InvalidOperationException("Collection restore mismatch.");
        foreach (var point in new[] { 4, 0, 2, 1, 3 })
        {
            copy.SelectedMeasurement = copy.Measurements.Single(m => m.Id == ids[point]); copy.ExportAnalysisCommand.Execute(null);
            if (!await copy.ExportResultsAsync(Path.Combine(directory, $"point-{point + 1}-parameters.csv"), true)) throw new InvalidOperationException(copy.ErrorMessage);
        }
        copy.SelectedMeasurement = copy.Measurements[2];
        await Render(copy, Path.Combine(directory, "measurement-analysis.png"), 1200, 1000, 0);
        await Render(copy, Path.Combine(directory, "measurement-setup.png"), 1200, 1000, 350, overviewPage: true);
        await Render(copy, Path.Combine(directory, "measurement-setup-compact.png"), 940, 680, 430, overviewPage: true);
        var evidence = new { Count = 5, FrequenciesHz = new[] { 120, 175 }, DampingRatios = new[] { .02, .025 },
            NegativeDirectionPoint = "P3", Order = ids, Coefficients = Enumerable.Range(0, 5).Select(p => new[] { MultiPointFixture.Compliance(p, 0), MultiPointFixture.Compliance(p, 1) }).ToArray(),
            SaveReopenVerified = true, IndependentPointFitsOnly = true };
        await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(evidence, new JsonSerializerOptions { WriteIndented = true }));
        report.Add(new { Sample = "five-point-collection", Evidence = evidence });
    }

    private static async Task ValidateSingleModes(List<object> report)
    {
        var imported = new MainWindowViewModel(); await imported.ImportAsync(Path.GetFullPath("data/fixtures/synthetic/isolated-mode-clean.frf"), _ => null);
        await Render(imported, "unified-input.png", 940, 680, 0);
        await imported.RunAnalysisAsync();
        var impact = new MainWindowViewModel(); await impact.CaptureFixtureAsync(false); impact.AcceptImpactCommand.Execute(null);
        await impact.ComputeSpectraAsync(); impact.OpenSpectralAnalysisCommand.Execute(null); await impact.RunAnalysisAsync();
        foreach (var (vm, name) in new[] { (imported, "unified-imported-single"), (impact, "unified-impact-single") })
        {
            if (vm.HasError || !vm.HasAnalysisResult || vm.AnalysisRows.Count != 1) throw new InvalidOperationException(vm.ErrorMessage);
            var path = Path.GetFullPath($"artifacts/validation/assistant/{name}.mtproj");
            if (!await vm.SaveProjectAsync(path)) throw new InvalidOperationException(vm.ErrorMessage);
            var copy = new MainWindowViewModel();
            if (!await copy.OpenProjectAsync(path) || !copy.AnalysisRows.SequenceEqual(vm.AnalysisRows)) throw new InvalidOperationException("Single-mode restore mismatch.");
            await Render(copy, name + "-top.png", 1200, 1000, 0);
            await Render(copy, name + "-curve.png", 940, 680, 350);
            copy.ExportAnalysisCommand.Execute(null);
            await Render(copy, name + "-export.png", 940, 680, 0, exportPage: true);
            report.Add(new { Sample = name, SingleMode = vm.AnalysisRows[0], Quality = vm.AnalysisQuality, SaveReopenVerified = true });
        }
    }

    private static async Task SaveVerifyAndRender(MainWindowViewModel vm, string name, List<object> report)
    {
        if (vm.HasError || vm.MultiMode?.Assessment is null) throw new InvalidOperationException(vm.ErrorMessage);
        var path = Path.GetFullPath($"artifacts/validation/assistant/{name}.mtproj");
        if (!await vm.SaveProjectAsync(path)) throw new InvalidOperationException(vm.ErrorMessage);
        var restored = new MainWindowViewModel();
        if (!await restored.OpenProjectAsync(path)) throw new InvalidOperationException(restored.ErrorMessage);
        if (!vm.MultiMode.Fit.Modes.SequenceEqual(restored.MultiMode!.Fit.Modes) ||
            !vm.MultiMode.Assessment.Metrics.SequenceEqual(restored.MultiMode.Assessment!.Metrics)) throw new InvalidOperationException("Save/reopen mismatch.");
        report.Add(new { Sample = name, Seeds = vm.MultiMode.Fit.InitialFrequencies, Modes = vm.MultiMode.Fit.Modes,
            ErrorPercent = vm.MultiMode.Fit.RelativeErrorPercent, vm.MultiMode.Assessment.IsStable, Checks = vm.MultiMode.Assessment.Metrics,
            Warnings = vm.MultiQuality, SaveReopenVerified = true });
        await Render(restored, name + "-top.png", 1200, 1000, 0);
        await Render(restored, name + "-checks.png", 940, 680, 1000);
        restored.SelectedExportSource = restored.ExportSources.Single(s => s.Kind == ExportSource.JointFit);
        foreach (var content in Enum.GetValues<ExportContent>().Where(c => c != ExportContent.Shapes))
        {
            restored.SelectedExportContent = restored.ExportContents.Single(c => c.Kind == content);
            if (!await restored.ExportResultsAsync(Path.GetFullPath($"artifacts/validation/assistant/{name}-{content}.csv"), true)) throw new InvalidOperationException(restored.ErrorMessage);
        }
        restored.SelectedExportContent = restored.ExportContents.Single(c => c.Kind == ExportContent.Curve);
        restored.SelectedExportFormat = restored.ExportFormats.Single(f => f.Kind == ExportFormat.Frf);
        var exported = Path.GetFullPath($"artifacts/validation/assistant/{name}-fitted.frf");
        if (!await restored.ExportResultsAsync(exported, true)) throw new InvalidOperationException(restored.ErrorMessage);
        if (!restored.MultiMode!.Fit.Samples.SequenceEqual((await new FrfReader().ReadFileAsync(exported)).ResolveUnit().Samples)) throw new InvalidOperationException("FRF roundtrip mismatch.");
        if (restored.IsDirty) throw new InvalidOperationException("Export changed project state.");
        await Render(restored, name + "-export.png", 940, 680, 0, exportPage: true);
        if (name == "time-domain")
        {
            restored.SelectedExportSource = restored.ExportSources.Single(s => s.Kind == ExportSource.ImpactH1);
            restored.SelectedExportFormat = restored.ExportFormats.Single(f => f.Kind == ExportFormat.Csv);
            if (!await restored.ExportResultsAsync(Path.GetFullPath("artifacts/validation/assistant/time-domain-h1.csv"), true)) throw new InvalidOperationException(restored.ErrorMessage);
        }
    }

    private static async Task Render(MainWindowViewModel model, string filename, int width, int height, double scroll, bool exportPage = false, bool overviewPage = false, bool sharedPage = false, bool structurePage = false)
    {
        model.SelectedTab = structurePage ? 8 : sharedPage ? 7 : overviewPage ? 0 : exportPage ? 6 : 2; var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        UserControl? view = structurePage ? Descendants(root).OfType<StructureView>().Single() : sharedPage ? Descendants(root).OfType<SharedModalView>().Single() : overviewPage ? null : exportPage ? Descendants(root).OfType<ExportView>().Single() : Descendants(root).OfType<ModalAnalysisView>().Single();
        var viewer = overviewPage ? Descendants(root).OfType<ScrollViewer>().First(v => Descendants(v).OfType<MeasurementSetupView>().Any())
            : view is ModalAnalysisView analysis ? (ScrollViewer)analysis.FindName("ResultsScroll")
            : view is StructureView structure ? (ScrollViewer)structure.FindName("SettingsScroll") : (ScrollViewer)view!.Content;
        viewer.ScrollToVerticalOffset(scroll);
        if (structurePage) model.SetStructureViewActive(true); // Offscreen host has no visible window; exercise the same command availability.
        root.UpdateLayout(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        if (exportPage && !((Button)view!.FindName("SaveExportButton")).IsEnabled) throw new InvalidOperationException("Export command is disabled despite valid data.");
        var background = new DrawingVisual(); using (var d = background.RenderOpen()) d.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(background); bitmap.Render(root);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(Path.Combine("artifacts/validation/assistant", filename)); encoder.Save(output);
        window.DataContext = null; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i); yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }
}
