using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Signals;
using OxyPlot.Series;

internal static partial class Program
{
    private sealed record SoakObservation(double WallSeconds, long FileBytes, long ManagedBytes, bool ForcedCollection,
        long WorkingSetBytes, long PrivateBytes, int Handles, int Threads, double PreviewEndSeconds, int MaxPoints);

    private static async Task ValidateSignalSoak(int seconds)
    {
        var directory = Path.GetFullPath("artifacts/validation/signal-soak");
        var run = Path.Combine(directory, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(run);
        var recording = Path.Combine(run, "paced.mtsignal");
        var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new CaptureNoHardware();
        var model = new MainWindowViewModel(hardware) { UseSignalDemo = true, VoltageRate = "102400" };
        var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        var observations = new List<SoakObservation>(); var screenshots = new List<string>();
        var wall = new Stopwatch(); Task? capture = null; long baselineHeap = 0; int maxPoints = 0;
        try
        {
            await model.InitializeSignalWorkspaceAsync(Path.Combine(run, "workspace.json"));
            // Includes the production view model, bounded UI relay, live plot, space probe and append-only writer.
            capture = model.StartSignalRecordingAsync(recording);
            using (var startup = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
                while (model.SignalLivePlot is null) { Require(!capture.IsCompleted, model.ErrorMessage); await Task.Delay(20, startup.Token); }
            wall.Start(); await Layout(); Save("capture-start");
            Console.WriteLine($"SOAK START {seconds} seconds at 102400 Hz, two channels. Evidence: {run}");
            await WriteProgress("recording");
            for (var second = 1; second <= seconds; second++)
            {
                var delay = TimeSpan.FromSeconds(second) - wall.Elapsed;
                if (delay > TimeSpan.Zero) await Task.Delay(delay);
                Require(!capture.IsCompleted, "Capture ended early: " + model.ErrorMessage);
                await Layout();
                var lines = model.SignalLivePlot!.Series.OfType<LineSeries>().ToArray();
                Require(lines.Length == 2, "Both preview channels must be present.");
                foreach (var line in lines)
                {
                    maxPoints = Math.Max(maxPoints, line.Points.Count);
                    Require(line.Points.Count is > 0 and <= 3002 && line.Points[^1].X - line.Points[0].X <= 5.00001, "Preview exceeded its bounded cache.");
                }
                if (second % 10 == 0 || second == seconds)
                {
                    var forced = second == 60 || second % 300 == 0 || second == seconds;
                    var heap = GC.GetTotalMemory(forced); using var process = Process.GetCurrentProcess(); process.Refresh();
                    var item = new SoakObservation(wall.Elapsed.TotalSeconds, new FileInfo(recording).Length, heap, forced,
                        process.WorkingSet64, process.PrivateMemorySize64, process.HandleCount, process.Threads.Count, lines[0].Points[^1].X, maxPoints);
                    if (second == 60) baselineHeap = heap;
                    if (observations.Count > 0) Require(item.FileBytes > observations[^1].FileBytes, "Recording file stopped growing.");
                    Require(Math.Abs(item.PreviewEndSeconds - wall.Elapsed.TotalSeconds) < 5, "Capture is no longer following real-time pacing.");
                    observations.Add(item); await WriteProgress("recording");
                    if (second % 60 == 0 || second == seconds)
                        Console.WriteLine($"SOAK {second}/{seconds}s, {item.FileBytes} bytes, managed {heap}, working set {item.WorkingSetBytes}, preview {maxPoints} points/channel.");
                }
                if (second == 60 || second == seconds / 2 || second == seconds) Save("capture-" + second);
            }
            if (baselineHeap != 0) Require(observations[^1].ManagedBytes - baselineHeap < 64L * 1048576, "Managed live memory grew beyond the 64 MiB post-warmup allowance.");
            var recordingSeconds = wall.Elapsed.TotalSeconds;
            var stopClock = Stopwatch.StartNew(); model.StopSignalCommand.Execute(null);
            Require(model.SignalCaptureState == "正在结束保存" && !model.StopSignalCommand.CanExecute(null), "Stop did not enter finalizing state.");
            root.UpdateLayout(); Save("finalizing"); await WriteProgress("stopping-and-verifying");
            await capture.WaitAsync(TimeSpan.FromMinutes(3)); capture = null; stopClock.Stop();
            Require(!model.HasError && model.SignalCaptureState == "已保存" && model.HasSignalRecording, model.ErrorMessage);
            model.SelectedTab = 9; await Layout(); Save("saved");
            using var saved = await Task.Run(() => SignalFileReader.OpenAsync(recording));
            Require(saved.Header.Origin == SignalOrigin.Simulation && saved.Footer.Completion == SignalCompletion.Stopped && saved.Footer.Message.Length == 0,
                "Wrong source or incomplete footer.");
            Require(saved.DurationSeconds >= seconds - 1 && saved.DurationSeconds <= recordingSeconds + 5, "Recording duration differs from paced wall time.");
            double maximumError = 0;
            foreach (var start in new[] { 0L, saved.SampleCount / 2, saved.SampleCount - 256 })
                for (var channel = 0; channel < 2; channel++)
                {
                    var values = await saved.ReadChannelAsync(channel, start, 256);
                    for (var i = 0; i < values.Length; i++)
                    {
                        var t = (start + i) / saved.Header.ActualRateHz;
                        var expected = channel == 0 ? .25 + Math.Sin(2 * Math.PI * 128 * t) + .4 * Math.Sin(2 * Math.PI * 320 * t)
                            : .6 * Math.Sin(2 * Math.PI * 128 * t + Math.PI / 4);
                        maximumError = Math.Max(maximumError, Math.Abs(values[i] - expected));
                    }
                }
            Require(maximumError < 1e-10, "Beginning, middle or tail samples differ from independent analytical values.");
            var analysisClock = Stopwatch.StartNew();
            model.SignalStartSeconds = Math.Max(0, Math.Floor(saved.DurationSeconds) - 2).ToString(CultureInfo.InvariantCulture);
            model.SignalEndSeconds = Math.Floor(saved.DurationSeconds).ToString(CultureInfo.InvariantCulture);
            model.SelectedTab = 10; await model.AnalyzeSignalAsync(); analysisClock.Stop();
            Require(!model.HasError && model.SignalResult is not null, model.ErrorMessage);
            Require(Math.Abs(model.SignalResult!.Statistics.Rms - Math.Sqrt(.6425)) < 1e-8, "Last two seconds have incorrect time-domain RMS.");
            await Layout(); Save("tail-analysis");
            await model.FlushSignalWorkspaceAsync();
            Require(errors.Messages.Count == 0 && hardware.OpenCalls == 0, string.Join(Environment.NewLine, errors.Messages));
            using var finalProcess = Process.GetCurrentProcess();
            var report = new
            {
                Status = "passed", Source = "Real-time paced synthetic voltage; production recorder and offscreen WPF; no NI or user workspace",
                Version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3), RequestedSeconds = seconds,
                IsEnduranceRun = seconds >= 1800, RecordingWallSeconds = recordingSeconds, RateHz = saved.Header.ActualRateHz,
                SamplesPerChannel = saved.SampleCount, saved.DurationSeconds, FileBytes = new FileInfo(recording).Length,
                RawFile = recording, Completion = saved.Footer.Completion.ToString(), StopAndAutomaticReopenMilliseconds = stopClock.Elapsed.TotalMilliseconds,
                TailAnalysisMilliseconds = analysisClock.Elapsed.TotalMilliseconds, MaximumSampleError = maximumError,
                MaxPreviewPointsPerChannel = maxPoints, ManagedGrowthAfterWarmupBytes = baselineHeap == 0 ? (long?)null : observations[^1].ManagedBytes - baselineHeap,
                ProcessPeakWorkingSetBytes = finalProcess.PeakWorkingSet64, Observations = observations,
                BindingErrors = errors.Messages, HardwareOpenCalls = hardware.OpenCalls, Screenshots = screenshots
            };
            var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(Path.Combine(run, "report.json"), json);
            await File.WriteAllTextAsync(Path.Combine(directory, seconds >= 1800 ? "report.json" : "smoke-report.json"), json);
            await WriteProgress("passed"); Console.WriteLine("SOAK PASSED: " + Path.Combine(run, "report.json"));
        }
        catch (Exception e)
        {
            await File.WriteAllTextAsync(Path.Combine(run, "failure.json"), JsonSerializer.Serialize(new { Error = e.ToString(), RequestedSeconds = seconds, Observations = observations }, new JsonSerializerOptions { WriteIndented = true }));
            throw;
        }
        finally
        {
            model.StopSignalOperation();
            if (capture is not null) { try { await capture.WaitAsync(TimeSpan.FromMinutes(3)); } catch (Exception e) { Console.Error.WriteLine("Cleanup: " + e.Message); } }
            window.DataContext = null; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await model.FlushSignalWorkspaceAsync(); model.DisposeSignals(); model.NewProject(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);
        }
        async Task Layout()
        {
            root.Measure(new Size(1200, 820)); root.Arrange(new Rect(0, 0, 1200, 820)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        }
        void Save(string name)
        {
            var bitmap = new RenderTargetBitmap(1200, 820, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var path = Path.Combine(run, name + ".png"); using var file = File.Create(path); encoder.Save(file); screenshots.Add(path);
        }
        async Task WriteProgress(string phase)
        {
            var json = JsonSerializer.Serialize(new { Phase = phase, RequestedSeconds = seconds, ElapsedSeconds = wall.Elapsed.TotalSeconds, Directory = run, Last = observations.LastOrDefault() }, new JsonSerializerOptions { WriteIndented = true });
            var temporary = Path.Combine(run, "progress.tmp"); await File.WriteAllTextAsync(temporary, json);
            File.Move(temporary, Path.Combine(run, "progress.json"), true);
            await File.WriteAllTextAsync(Path.Combine(directory, "latest-run.txt"), run);
        }
    }
}
