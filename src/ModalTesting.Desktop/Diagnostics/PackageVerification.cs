using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace ModalTesting.Desktop.Diagnostics;

// Explicit developer command. Never opens the normal per-user workspace or NI provider.
internal static partial class PackageVerification
{
    internal static async Task RunAsync(string outputDirectory)
    {
        if (!Path.IsPathFullyQualified(outputDirectory)) throw new ArgumentException("Verification output must be an absolute, new directory.");
        outputDirectory = Path.GetFullPath(outputDirectory);
        if (Directory.Exists(outputDirectory) || File.Exists(outputDirectory)) throw new IOException("Verification output already exists; nothing was changed.");
        Directory.CreateDirectory(outputDirectory);
        var errors = new PackageBindingErrors(); var previousLevel = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new PackageNoHardware(); var model = new MainWindowViewModel(hardware);
        var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        try
        {
            await model.InitializeSignalWorkspaceAsync(Path.Combine(outputDirectory, "workspace.json"));
            var recording = Path.Combine(outputDirectory, "synthetic.mtsignal");
            // Known immutable input for package diagnostics; no simulated acquisition interface.
            var header = new Core.Signals.SignalHeader(Guid.NewGuid(), DateTimeOffset.UtcNow, Core.Signals.SignalOrigin.Simulation,
                "Package verification fixture", "NOT-MEASURED", 4096, 4096,
                [new("Reference", "check/0", "V", "DC", 10, 0), new("Response", "check/1", "V", "DC", 10, 0)]);
            await using (var writer = await SignalFileWriter.CreateAsync(recording, header))
            {
                for (var first = 0; first < 18432; first += 1024)
                    await writer.AppendAsync(new(first, Enumerable.Range(first, 1024).Select(i =>
                        new RawVoltageSample(.25 + Math.Sin(2*Math.PI*128*i/4096d) + .4*Math.Sin(2*Math.PI*320*i/4096d),
                            .6*Math.Sin(2*Math.PI*128*i/4096d + Math.PI/4)))));
                await writer.CompleteAsync(new(18432, DateTimeOffset.UtcNow, Core.Signals.SignalCompletion.Stopped, ""));
            }
            await model.OpenSignalAsync(recording);
            Check(!model.HasError && model.HasSignalRecording && window.Icon is not null, model.ErrorMessage);
            var originalHash = await Hash(recording);
            model.SignalRegionName = "Reference"; model.SelectSignalRange(0, 2); model.AddSignalRegion();
            model.SignalRegionName = "Comparison"; model.SelectSignalRange(2, 4); model.AddSignalRegion(); await model.ComputeSignalRegionsAsync();
            model.SignalBandMinimum = "100"; model.SignalBandMaximum = "200";
            Check(model.SignalBandRows.Count == 2 && Math.Abs(model.SignalBandRows[0].MeanSquare - .5) < 1e-9, "Band truth check failed.");
            var setPath = Path.Combine(outputDirectory, "comparison.mtsignalset");
            var csvPath = Path.Combine(outputDirectory, "comparison.csv");
            await model.SaveSignalRegionsAsync(setPath); await model.SaveSignalRegionsAsync(csvPath, true);
            Check(!model.HasError && File.Exists(setPath) && (await File.ReadAllTextAsync(csvPath)).Contains("rms_psd_estimate"), "Collection or CSV export failed.");
            await model.OpenSignalRegionsAsync(setPath); await model.ComputeSignalRegionsAsync();
            Check(!model.HasError && model.SignalBandRows.Count == 2 && Math.Abs(model.SignalBandRows[0].MeanSquare - .5) < 1e-9, "Collection recomputation failed.");
            Check(originalHash == await Hash(recording), "Postprocessing modified the raw data.");
            model.SelectedTab = 10; await Layout();
            var view = Descendants(root).OfType<SignalAnalysisView>().Single();
            ((TabItem)view.FindName("SignalRegionsTab")).IsSelected = true;
            var regions = Descendants(root).OfType<SignalRegionsView>().Single();
            ((ComboBox)regions.FindName("RegionPageSelector")).SelectedIndex = 1; await Layout();
            var bitmap = new RenderTargetBitmap(1200, 820, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var png = File.Create(Path.Combine(outputDirectory, "workbench.png"))) encoder.Save(png);
            // Exercise the packaged PDF dependency, font rendering and native WPF dependencies as well as OxyPlot.
            using (var pdf = new PdfDocument())
            {
                var page = pdf.AddPage(); using var graphics = XGraphics.FromPdfPage(page);
                graphics.DrawString("Package verification / simulated signal", new XFont("Segoe UI", 16), XBrushes.Black, new XPoint(40, 60));
                pdf.Save(Path.Combine(outputDirectory, "dependency-check.pdf"));
            }
            var bandMeanSquare = model.SignalBandRows[0].MeanSquare;
            await model.AnalyzeSignalAsync(); Check(!model.HasError && model.SignalResult is not null, model.ErrorMessage);
            var signalStatistics = model.SignalResult!.Statistics;
            model.SetBackgroundReference();
            Check(model.BackgroundReference is not null && model.BackgroundMetrics is not null, "Background baseline was not created.");
            var setupEditor = model.CreateSignalSetupEditor();
            var sensorChannel = setupEditor.SelectedChannel;
            sensorChannel.SensorName = "Packaged sensor";
            sensorChannel.Calibration.SensorType = sensorChannel.Calibration.SensorTypes.Single(t => t.Kind == Core.Signals.SignalSensorKind.Force);
            sensorChannel.Calibration.SensitivityText = "10";
            var sensorId = setupEditor.Snapshot().Channels[0].Sensor!.SensorId;
            setupEditor.DetachSensor();
            Check(model.ApplySignalSetup(setupEditor.Snapshot(), setupEditor.SnapshotCatalog()), "Could not apply the project sensor catalog.");
            var projectPath = Path.Combine(outputDirectory, "signal-project.mtproj");
            Check(await model.SaveProjectAsync(projectPath), model.ErrorMessage);
            var copyPath = Path.Combine(outputDirectory, "带数据副本", "signal-copy.mtproj");
            Directory.CreateDirectory(Path.GetDirectoryName(copyPath)!);
            Check(await model.SaveProjectAsync(copyPath), model.ErrorMessage);
            var archivedPath = model.ProjectSignalRecords.Single().FilePath;
            Check(originalHash == await Hash(archivedPath), "Project archive changed raw data.");
            model.NewProject();
            Check(await model.OpenProjectAsync(copyPath), model.ErrorMessage);
            Check(!model.IsDirty && model.SignalResult?.Statistics == signalStatistics && model.SignalRegions.Count == 2,
                "Project copy did not restore its analysis and regions.");
            Check(model.BackgroundReference is not null && model.BackgroundComparison is null, "Background reference was lost or stale results were restored.");
            await model.LoadBackgroundReferenceAsync();
            Check(!model.HasError && model.BackgroundComparison is { Compatible: false }, "Background baseline did not reload, or self-comparison was accepted.");
            await model.SaveSignalOutputAsync(Path.Combine(outputDirectory, "background-diagnostic.csv"), "background");
            Check(!model.HasError && File.Exists(Path.Combine(outputDirectory, "background-diagnostic.csv")), "Background CSV was not exported.");
            Check(model.SignalSensors.Components.Single().SensorId == sensorId && model.SignalCaptureSetup.Channels.All(c => c.Sensor is null),
                "Unbound sensor catalog did not survive project Save As.");
            await model.FlushSignalWorkspaceAsync();
            await VerifyContinuousTransfer(outputDirectory, hardware);
            await VerifyContinuousTransfer(outputDirectory, hardware, true);
            await VerifyAdvancedShared(outputDirectory, hardware);
            await VerifySingleRefinement(outputDirectory, hardware);
            await VerifyVectorFitting(outputDirectory, hardware);
            await VerifyCmif(outputDirectory, hardware);
            Check(errors.Messages.Count == 0 && hardware.Calls == 0, "Unexpected binding error or hardware access.");
            var report = new
            {
                Status = "passed", Version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3),
                ProcessPath = Environment.ProcessPath, BaseDirectory = AppContext.BaseDirectory,
                Runtime = RuntimeInformation.FrameworkDescription, RuntimeAssembly = typeof(object).Assembly.Location,
                WpfAssembly = typeof(Window).Assembly.Location, PlotAssembly = typeof(OxyPlot.PlotModel).Assembly.Location,
                PdfAssembly = typeof(PdfDocument).Assembly.Location, Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
                NumericsAssembly = typeof(MathNet.Numerics.LinearAlgebra.Matrix<double>).Assembly.Location,
                Source = "Explicit simulated signal; isolated verification workspace; offscreen WPF", HardwareCalls = hardware.Calls,
                RawUnchanged = true, CollectionRecomputed = true, CsvExported = true, PdfDependencyRendered = true,
                ProjectArchived = true, ProjectCopyReopened = true, ProjectAnalysisRestored = true, SensorCatalogRestored = true,
                ContinuousH1Restored = true, RecordedImpactsRestored = true, AdvancedScanRestored = true, AdvancedSharedRestored = true, ResponseConsistencyRestored = true, CmifRestored = true, PolyreferenceCoreValidated = true, PolyreferenceWorkflowRestored = true,
                VectorFittingVerified = true, RepeatedGroupsRestored = true, NamedAnalysisVersionsRestored = true, SharedRefinementRestored = true, SingleRefinementRestored = true, SingleCandidateReviewRestored = true, SingleAnalysisVersionsRestored = true, SingleSaveTargetGuarded = true, SingleScanDiagnosticsRestored = true, SingleRepresentativesVerified = true, ModalInputDiagnosisVerified = true, DisplayRenameCompatible = true, BandMeanSquare = bandMeanSquare, BindingErrors = errors.Messages
            };
            await File.WriteAllTextAsync(Path.Combine(outputDirectory, "package-check.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception error)
        {
            await File.WriteAllTextAsync(Path.Combine(outputDirectory, "failure.txt"), error.ToString()); throw;
        }
        finally
        {
            model.StopSignalOperation();
            window.DataContext = null; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await model.FlushSignalWorkspaceAsync(); model.DisposeSignals(); model.NewProject(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previousLevel;
        }
        async Task Layout()
        {
            root.Measure(new Size(1200, 820)); root.Arrange(new Rect(0, 0, 1200, 820)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        }
    }
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static async Task VerifyContinuousTransfer(string directory, PackageNoHardware hardware, bool impacts = false)
    {
        var model = new MainWindowViewModel(hardware);
        try
        {
            var channels = new[] { new Core.Signals.SignalChannel("Force", "check/0", "V", "DC", 10, 0), new Core.Signals.SignalChannel("Response", "check/1", "V", "DC", 10, 0) };
            var setup = Core.Signals.SignalSetup.VoltagePair();
            setup = new(setup.Id, 2, setup.Channels.Select((c, i) => c with { Sensor = new(Guid.NewGuid(), Guid.NewGuid(), "Check sensor", "", "", "Z", 1,
                i == 0 ? new(Core.Signals.SignalSensorKind.Force, 1, Core.Signals.SignalSensitivityUnit.VoltsPerNewton, Core.Signals.SignalOutputUnit.Newton)
                    : new(Core.Signals.SignalSensorKind.Acceleration, 1, Core.Signals.SignalSensitivityUnit.VoltsPerAcceleration, Core.Signals.SignalOutputUnit.MetresPerSecondSquared)) }).ToArray());
            var header = new Core.Signals.SignalHeader(Guid.NewGuid(), DateTimeOffset.UtcNow, Core.Signals.SignalOrigin.Simulation, "Package H1", "TEST", 1024, 1024, channels).WithSetup(setup);
            var stem = impacts ? "recorded-impacts" : "continuous-h1";
            var path = Path.Combine(directory, stem + ".mtsignal"); var random = new Random(383);
            var samples = Enumerable.Range(0, 1024).Select(i => impacts ? (i is 64 or 384 or 704 ? 1d : 0) : random.NextDouble() - .5).Select(v => new RawVoltageSample(v, 2 * v)).ToArray();
            await using (var writer = await SignalFileWriter.CreateAsync(path, header))
            { await writer.AppendAsync(new(0, samples)); await writer.CompleteAsync(new(1024, DateTimeOffset.UtcNow, Core.Signals.SignalCompletion.Stopped, "")); }
            await model.OpenSignalAsync(path); model.SignalStartSeconds = "0"; model.SignalEndSeconds = "1"; model.SignalSegmentLength = "256";
            Check(model.PrepareFrequencyWorkspace(), model.ErrorMessage);
            var editor = model.FrequencyTransferEditor!;
            if (impacts)
            {
                editor.AnalysisMode = 1; editor.ImpactThreshold = "0.5"; editor.ImpactPreTrigger = "32";
                await model.DetectSignalImpactsAsync(editor); Check(editor.ImpactRows.Count == 3, editor.Message); editor.AcceptCleanImpacts();
            }
            await model.ComputeSignalTransferAsync(editor);
            Check(editor.Results.Count == 1 && Math.Abs(editor.Results[0].Bins[25].H1!.Value.Real - 2) < 1e-10, "Packaged continuous H1 failed.");
            var draftPath = Path.Combine(directory, stem + "-draft.mtproj");
            editor.TabIndex = 2; Check(await model.SaveProjectAsync(draftPath), model.ErrorMessage);
            model.NewProject(); Check(await model.OpenProjectAsync(draftPath), model.ErrorMessage);
            editor = model.FrequencyTransferEditor!;
            Check(model.SelectedTab == 4 && !model.IsDirty && editor is { IsSaved: false, HasResults: true, CanCompute: true, TabIndex: 2 }, "Packaged editable H1 draft was not restored.");
            if (impacts) Check(editor.ImpactReview?.AcceptedCount == 3, "Packaged draft impact decisions were not restored.");
            editor.MinimumHz = "12"; editor.MaximumHz = "400";
            Check(model.CanEnterModalFromFrequency, "Packaged H1 cannot continue to modal analysis."); model.EnterModalFromFrequency();
            Check(model.SelectedTab == 2 && model.Measurements.Count == 1 && !model.HasFit, "Packaged H1 did not reuse the empty item or unexpectedly fitted it.");
            var project = Path.Combine(directory, stem + ".mtproj"); Check(await model.SaveProjectAsync(project), model.ErrorMessage);
            model.NewProject(); Check(await model.OpenProjectAsync(project), model.ErrorMessage);
            Check(model.CurrentSignalTransfer is not null && model.CanViewSignalTransfer && model.ProjectSignalRecords.Count == 1, "Packaged H1 source was not restored.");
            if (impacts) Check(model.CreateSavedTransferEditor().ImpactReview?.AcceptedCount == 3, "Packaged impact decisions were not restored.");
            var snapshot = model.CaptureProject();
            foreach (var source in new[] { Storage.Exports.ExportSource.ImportedFrf, Storage.Exports.ExportSource.SignalH1 })
            {
                var csv = Path.Combine(directory, stem + "-" + source + ".csv");
                model.SelectedExportSource = model.ExportSources.Single(s => s.Kind == source);
                Check(await model.ExportResultsAsync(csv), model.ErrorMessage);
                var report = Storage.Exports.AnalysisReport.Prepare(snapshot, source, "Package check", "Synthetic", "check");
                var subtitle = Reporting.ReportFigures.Model("Package check", report).Subtitle;
                Check(subtitle.Contains(impacts ? "模拟敲击分段 H1" : "模拟连续记录 H1") && !subtitle.Contains("回放"), "Packaged report mislabels H1 origin.");
            }
            if (!impacts)
            {
                // Reuse the existing diagnostic H1 to exercise the packaged matrix dependency and persistence.
                // This constant accelerance has no claimed physical modal truth.
                model.AnalysisMethod = model.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced);
                model.AdvancedHighOrder = "16"; await model.RunAnalysisAsync();
                Check(model.AdvancedModal?.Orders.Count == 7, "Packaged advanced scan failed: " + model.ErrorMessage);
                var advancedPath = Path.Combine(directory, "advanced-scan.mtproj"); Check(await model.SaveProjectAsync(advancedPath), model.ErrorMessage);
                model.NewProject(); Check(await model.OpenProjectAsync(advancedPath), model.ErrorMessage);
                Check(model.AdvancedModal?.Orders.Count == 7 && !model.IsDirty, "Packaged advanced scan did not reopen.");
                model.ExportAnalysisCommand.Execute(null);
                Check(await model.ExportResultsAsync(Path.Combine(directory, "advanced-scan.csv")), model.ErrorMessage);
            }
        }
        finally { model.DisposeSignals(); }
    }
    private static async Task<string> Hash(string path) { await using var stream = File.OpenRead(path); return Convert.ToHexString(await SHA256.HashDataAsync(stream)); }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var descendant in Descendants(child)) yield return descendant;
    }
    private sealed class PackageBindingErrors : TraceListener
    {
        public List<string> Messages { get; } = [];
        public override void Write(string? message) { if (!string.IsNullOrWhiteSpace(message)) Messages.Add(message); }
        public override void WriteLine(string? message) => Write(message);
    }
    private sealed class PackageNoHardware : IVoltageDeviceProvider
    {
        public int Calls;
        public IReadOnlyList<VoltageDevice> GetDevices() { Calls++; throw new InvalidOperationException("Package checks cannot enumerate NI devices."); }
        public IVoltageStream Open(VoltageCaptureSettings settings) { Calls++; throw new InvalidOperationException("Package checks cannot open NI devices."); }
    }
}
