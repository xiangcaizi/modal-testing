using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Acquisition.Signals;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using OxyPlot.Axes;
using OxyPlot.Series;
using OxyPlot.Wpf;

internal static partial class Program
{
    private static async Task ValidateSignalInspection()
    {
        var directory = Path.GetFullPath("artifacts/validation/signal-inspection"); Directory.CreateDirectory(directory);
        var recording = Path.Combine(directory, "analytical-voltage.mtsignal");
        if (File.Exists(recording)) File.Delete(recording);
        using (var source = new DemoSignalSource(4096, false, 131072))
        await using (var writer = await SignalFileWriter.CreateAsync(recording, source.Header))
        {
            await foreach (var block in source.ReadAsync()) await writer.AppendAsync(block);
            await writer.CompleteAsync(new(131072, DateTimeOffset.UtcNow, SignalCompletion.SourceEnded, "Offline inspection fixture"));
        }
        var original = await Hash(recording);
        var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var model = new MainWindowViewModel(); var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        var screenshots = new List<string>(); var reports = new List<object>();
        try
        {
            Require(await model.OpenSignalAsync(recording), model.ErrorMessage); await Layout();
            var view = Descendants(root).OfType<SignalAnalysisView>().Single();
            await model.RefreshSignalViewportAsync(0, 32, 800); await Layout(); Save("overview");
            model.SignalSegmentLength = "1024"; model.SelectSignalRange(12.125, 13.625); await Layout(); Save("selection-preview");
            Require(model.SignalParameterPreview.Contains("11 段平均"), "Incorrect Welch preview.");
            var axis = model.SignalTimePlot!.Axes.Single(a => a.Position == AxisPosition.Bottom);
            axis.Zoom(12.5, 12.52); model.SignalTimePlot.InvalidatePlot(false); await Layout();
            for (var i = 0; i < 40 && !model.SignalWaveformDetail.Contains("原始样本/通道"); i++) { await Task.Delay(25); await Layout(); }
            Require(model.SignalWaveformDetail.Contains("原始样本/通道"), "Axis event did not reload samples.");
            foreach (var p in ((LineSeries)model.SignalTimePlot.Series[0]).Points)
                Require(Math.Abs(p.Y - (.25 + Math.Sin(2 * Math.PI * 128 * p.X) + .4 * Math.Sin(2 * Math.PI * 320 * p.X))) < 1e-10, "Zoomed samples differ from the analytical source.");
            Save("raw-sample-detail");
            await Layout(940, 680); Save("detail-compact", 940, 680);
            Require(((PlotView)view.FindName("TimePlot")).ActualHeight >= 170, "Compact layout collapsed the waveform.");
            var computeButton = (Button)view.FindName("ComputeSignal");
            Require(computeButton.ActualHeight >= 30 && computeButton.TransformToAncestor(root).Transform(new Point(0, computeButton.ActualHeight)).Y <= 680, "Compute action is outside the compact viewport.");
            var settings = (ScrollViewer)view.FindName("SignalSettingsScroll");
            model.SignalSegmentLength = "8192"; await Layout(); ((TextBox)view.FindName("SignalLengthInput")).BringIntoView(); await Layout(); Save("invalid-short-selection");
            Require(!model.CanAnalyzeSignal && model.SignalLengthError.Length > 0, "Short selection was not rejected before computation.");
            model.SignalSegmentLength = "1024"; settings.ScrollToBottom(); await Layout(); Save("parameter-preview");
            await model.AnalyzeSignalAsync(); Require(!model.HasError, model.ErrorMessage);
            Require(model.SignalResult!.AverageCount == 11 && Math.Abs(model.SignalResult.Spectrum[32].FftPeakAmplitude - 1) < 1e-9, "Analysis disagrees with the preview.");
            var computed = model.SignalResult; await model.RefreshSignalViewportAsync(12.5, 12.52, 800);
            Require(ReferenceEquals(computed, model.SignalResult), "Zoom changed the analysis result.");
            await Layout(1440, 960); Save("analysis-and-detail", 1440, 960);
            await model.SaveSignalOutputAsync(Path.Combine(directory, "selected-spectrum.csv"), "spectrum");
            await model.SaveSignalOutputAsync(Path.Combine(directory, "selected-analysis.json"), "recipe");
            Require(original == await Hash(recording), "Raw recording changed.");

            var longPath = Path.GetFullPath("artifacts/validation/signals/one-hour-analytical.mtsignal");
            if (!File.Exists(longPath))
            {
                longPath = Path.Combine(directory, "one-hour-analytical.mtsignal");
                if (File.Exists(longPath)) File.Delete(longPath);
                using var source = new DemoSignalSource(4096, false, 14745600);
                await using var writer = await SignalFileWriter.CreateAsync(longPath, source.Header);
                await foreach (var block in source.ReadAsync()) await writer.AppendAsync(block);
                await writer.CompleteAsync(new(14745600, DateTimeOffset.UtcNow, SignalCompletion.SourceEnded, "Accelerated one-hour sample coverage, not a one-hour real-time test"));
            }
            var longHash = await Hash(longPath); var clock = Stopwatch.StartNew();
            var open = model.OpenSignalAsync(longPath); await Task.Delay(50); await Layout();
            if (model.IsSignalProcessing) Save("reading-progress");
            Require(await open, model.ErrorMessage); var openMs = clock.Elapsed.TotalMilliseconds;
            await Layout(); await Task.Delay(200); await Layout();
            clock.Restart(); await model.RefreshSignalViewportAsync(3598.5, 3598.51, 800); var zoomMs = clock.Elapsed.TotalMilliseconds;
            Require(model.SignalWaveformDetail.Contains("原始样本/通道"), "Long-record zoom did not show samples.");
            model.SignalTimePlot!.Axes.Single(a => a.Position == AxisPosition.Bottom).Zoom(3598.5, 3598.51);
            model.SignalTimePlot.InvalidatePlot(false); await Layout(); Save("long-record-detail");
            model.SelectSignalRange(3598, 3600); model.SignalSegmentLength = "4096"; clock.Restart(); await model.AnalyzeSignalAsync(); var analyzeMs = clock.Elapsed.TotalMilliseconds;
            Require(!model.HasError && model.SignalResult is not null, model.ErrorMessage);
            model.FullSignalRangeCommand.Execute(null); var run = model.AnalyzeSignalAsync(); await Task.Delay(50); await Layout();
            if (model.IsSignalProcessing) Save("analysis-progress");
            clock.Restart(); model.StopSignalOperation(); await run; var cancelMs = clock.Elapsed.TotalMilliseconds;
            Require(!model.IsBusy && !model.IsSignalProcessing, "Cancel did not release commands.");
            // Exercise a long CSV cancellation with an existing output and a real visible progress bar.
            if (model.SignalResult is null) { await model.AnalyzeSignalAsync(); Require(model.SignalResult is not null, model.ErrorMessage); }
            var output = Path.Combine(directory, "cancelled-output.csv"); await File.WriteAllTextAsync(output, "preserve-existing-output");
            var export = model.SaveSignalOutputAsync(output, "time"); await Task.Delay(60); await Layout(); Save("export-progress");
            Require(model.IsSignalProcessing, "Long export unexpectedly finished before cancellation.");
            Require(((ProgressBar)view.FindName("SignalTaskProgress")).ActualHeight >= 4, "Progress bar is not laid out.");
            clock.Restart(); model.StopSignalOperation(); await export; var exportCancelMs = clock.Elapsed.TotalMilliseconds;
            Require(await File.ReadAllTextAsync(output) == "preserve-existing-output", "Cancelled export replaced existing output.");
            Require(!Directory.GetFiles(directory, "*.tmp").Any(), "Cancelled output left a temporary file.");
            Require(longHash == await Hash(longPath), "Long raw recording changed.");
            reports.Add(new { LongRecordBytes = new FileInfo(longPath).Length, SamplesPerChannel = 14745600, OpenMilliseconds = openMs,
                DetailMilliseconds = zoomMs, TwoSecondAnalysisMilliseconds = analyzeMs, AnalysisCancelMilliseconds = cancelMs,
                ExportCancelMilliseconds = exportCancelMs, ProcessLifetimePeakWorkingSetBytes = Process.GetCurrentProcess().PeakWorkingSet64 });
            Require(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new
            {
                Source = "Analytical simulated records; no hardware, no real-time one-hour run", AdaptiveSamples = true, SelectionPreview = true,
                CancelPreservedExistingOutput = true, RawHashesUnchanged = true, Measurements = reports, Screenshots = screenshots, BindingErrors = errors.Messages
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal inspection, progress and WPF validation passed: " + directory);
        }
        finally
        {
            window.DataContext = null; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); model.DisposeSignals(); model.NewProject(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);
        }
        async Task Layout(int width = 1200, int height = 820)
        {
            root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        }
        void Save(string name, int width = 1200, int height = 820)
        {
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var path = Path.Combine(directory, name + ".png"); using var file = File.Create(path); encoder.Save(file); screenshots.Add(path);
        }
        static async Task<string> Hash(string path) { await using var file = File.OpenRead(path); return Convert.ToHexString(await SHA256.HashDataAsync(file)); }
    }
}
