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
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Numerics.Signals;
using ModalTesting.Storage.Signals;
using OxyPlot.Wpf;

internal static partial class Program
{
    private static async Task ValidateSignals()
    {
        var directory = Path.GetFullPath("artifacts/validation/signals"); Directory.CreateDirectory(directory);
        var bindingErrors = new BindingErrors();
        PresentationTraceSources.DataBindingSource.Listeners.Add(bindingErrors);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var model = new MainWindowViewModel { UseSignalDemo = true, VoltageRate = "4096" };
        var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        var screenshots = new List<string>();
        Task? recording = null;
        try
        {
            var record = Output("live-demo.mtsignal");
            var operation = recording = model.StartSignalRecordingAsync(record);
            await Task.Delay(1800); await Layout(); Save("recording", 1200, 820);
            var capture = Descendants(root).OfType<SignalCaptureView>().Single();
            Require(((Button)capture.FindName("StopRecording")).IsEnabled, "Stop button unavailable while recording.");
            Require(((PlotView)capture.FindName("LivePlot")).Model is not null, "Live plot missing.");
            await Layout(940, 680); Save("recording-compact", 940, 680);
            Require(((PlotView)capture.FindName("LivePlot")).ActualHeight >= 180, "Compact window collapses the live plot.");
            model.StopSignalCommand.Execute(null); await operation;
            Require(!model.HasError && model.HasSignalRecording && model.SelectedTab == 10, model.ErrorMessage);
            await Layout(); Save("record-open", 1200, 820);
            var analysis = Descendants(root).OfType<SignalAnalysisView>().Single();
            Require(((ComboBox)analysis.FindName("ChannelSelector")).SelectedIndex == 0, "Channel selection is blank.");
            model.SignalStartSeconds = "0"; model.SignalEndSeconds = "1"; model.SignalSegmentLength = "4096";
            await model.AnalyzeSignalAsync(); Require(!model.HasError && model.SignalResult is not null, model.ErrorMessage);
            Require(Math.Abs(model.SignalResult!.Spectrum[128].FftPeakAmplitude - 1) < 1e-10, "Wrong demo amplitude.");
            await Layout(); Save("analysis-fft", 1200, 820);
            model.SignalCurve = model.SignalCurves[2]; await Layout(); Save("analysis-psd", 1200, 820);
            await Layout(940, 680); Save("analysis-compact", 940, 680);
            var tabs = (TabControl)analysis.FindName("ResultTabs"); tabs.SelectedIndex = 1;
            await Layout(); Save("statistics", 1200, 820);
            await Layout(940, 680); Save("statistics-compact", 940, 680);
            var originalHash = SHA256.HashData(await File.ReadAllBytesAsync(record));
            await model.SaveSignalOutputAsync(Path.Combine(directory, "demo-analysis.json"), "recipe");
            await model.SaveSignalOutputAsync(Path.Combine(directory, "demo-spectrum.csv"), "spectrum");
            await model.SaveSignalOutputAsync(Path.Combine(directory, "demo-time.csv"), "time");
            await model.OpenSignalRecipeAsync(Path.Combine(directory, "demo-analysis.json"));
            await model.AnalyzeSignalAsync(); Require(!model.HasError && model.SignalResult!.Options.SampleCount == 4096, model.ErrorMessage);
            var afterHash = SHA256.HashData(await File.ReadAllBytesAsync(record));
            Require(originalHash.SequenceEqual(afterHash), "Post-processing modified the original.");
            var partial = Output("interrupted-demo.mtsignal"); File.Copy(record, partial);
            using (var file = new FileStream(partial, FileMode.Open, FileAccess.Write)) file.SetLength(file.Length - 13);
            Require(await model.OpenSignalAsync(partial), model.ErrorMessage); Require(model.SignalIntegrity.Contains("中断"), "Recovery status missing.");
            tabs.SelectedIndex = 0; await Layout(); Save("interrupted-record", 1200, 820);
            var stress = await ValidateLongSignal(directory);
            Require(bindingErrors.Messages.Count == 0, string.Join(Environment.NewLine, bindingErrors.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new
            {
                ManualStop = true, Source = "Analytical simulation, not NI hardware", OriginalUnchanged = true,
                RecipeReopened = true, InterruptedRecordRecovered = true, Screenshots = screenshots,
                BindingErrors = bindingErrors.Messages, LongRecording = stress,
                Rendering = "Offscreen WPF at 940x680 and 1200x820 DIP; no physical hardware or monitor test."
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Continuous signal workflow, long recording and WPF rendering passed: " + directory);
        }
        finally
        {
            model.StopSignalOperation(); if (recording is not null) await recording;
            window.DataContext = null;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); model.DisposeSignals(); model.NewProject(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingErrors);
        }
        string Output(string name) { var path = Path.Combine(directory, name); if (File.Exists(path)) File.Delete(path); return path; }
        async Task Layout(int width = 1200, int height = 820)
        {
            root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        }
        void Save(string name, int width, int height)
        {
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var path = Path.Combine(directory, name + ".png"); using var file = File.Create(path); encoder.Save(file); screenshots.Add(path);
        }
    }

    private static Task<object> ValidateLongSignal(string directory) => Task.Run<object>(async () =>
    {
        // Accelerated analytical data with one hour of sample timestamps, not an elapsed-hour device endurance test.
        var path = Path.Combine(directory, "one-hour-analytical.mtsignal"); if (File.Exists(path)) File.Delete(path);
        var clock = Stopwatch.StartNew(); var heapBefore = GC.GetTotalMemory(true);
        using var source = new DemoSignalSource(4096, false, 4096);
        var samples = new List<RawVoltageSample>(); await foreach (var block in source.ReadAsync()) samples.AddRange(block.Samples);
        await using (var writer = await SignalFileWriter.CreateAsync(path, source.Header))
        {
            for (var i = 0; i < 3600; i++) await writer.AppendAsync(new RawVoltageBlock(i * 4096L, samples));
            await writer.CompleteAsync(new(3600L * 4096, DateTimeOffset.UtcNow, SignalCompletion.SourceEnded, "Accelerated analytical fixture"));
        }
        using var reader = await SignalFileReader.OpenAsync(path);
        Require(reader.DurationSeconds == 3600 && new FileInfo(path).Length > 64L * 1024 * 1024, "Long record is too short.");
        var last = await reader.ReadChannelAsync(0, reader.SampleCount - 4096, 4096);
        Require(last.SequenceEqual(samples.Select(s => s.Channel1Volts)), "Sparse-index range mismatch at the end of a large record.");
        var result = await new SignalAnalyzer().AnalyzeAsync(reader, new(0, 0, reader.SampleCount, 4096, 50, SignalWindow.Hann, true));
        Require(Math.Abs(result.Statistics.Mean - .25) < 1e-9, "Wrong long-record mean.");
        Require(Math.Abs(result.Spectrum.Sum(p => p.PowerDensity) - .58) < 1e-9, "Wrong integrated long-record PSD.");
        Require(result.AverageCount == 7199 && result.Waveform.Count <= 3000 && reader.Overview(0).Count <= 4096, "Long analysis is incomplete or display unbounded.");
        return new { SamplesPerChannel = reader.SampleCount, DurationSeconds = reader.DurationSeconds, Bytes = new FileInfo(path).Length,
            WelchAverages = result.AverageCount, PsdIntegral = result.Spectrum.Sum(p => p.PowerDensity), Mean = result.Statistics.Mean,
            ManagedHeapBeforeBytes = heapBefore, ManagedHeapAfterBytes = GC.GetTotalMemory(true), ElapsedSeconds = clock.Elapsed.TotalSeconds,
            PhysicalHardware = false, AcceleratedAnalyticalFixture = true };
    });
}
