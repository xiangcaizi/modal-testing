using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using OxyPlot.Series;
using OxyPlot.Wpf;

internal static partial class Program
{
    private static async Task ValidateSignalCaptureHealth()
    {
        var directory = Path.GetFullPath("artifacts/validation/signal-capture"); Directory.CreateDirectory(directory);
        var run = Path.Combine(directory, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(run);
        var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var provider = new CaptureNoHardware(); var probe = new CaptureValidationProbe();
        var model = new MainWindowViewModel(provider, probe) { UseSignalDemo = true, VoltageRate = "4096" };
        var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        var screenshots = new List<string>(); var heaps = new List<object>();
        Task? active = null; MainWindowViewModel? soakModel = null;
        try
        {
            await model.InitializeSignalWorkspaceAsync(Path.Combine(run, "workspace.json"));
            model.SelectedTab = 9; await Layout(); Save("ready");
            var capture = Descendants(root).OfType<SignalCaptureView>().Single();
            probe.Bytes = SignalStorageMonitor.ReserveBytes;
            await model.StartSignalRecordingAsync(Path.Combine(run, "preflight.mtsignal")); await Layout(); Save("preflight-low-space");
            Require(!File.Exists(Path.Combine(run, "preflight.mtsignal")) && model.SignalCaptureState == "未开始", "Preflight did not prevent recording.");
            probe.Bytes = 500L * 1048576;
            var lowPath = Path.Combine(run, "low-space.mtsignal"); active = model.StartSignalRecordingAsync(lowPath);
            await WaitUntil(() => model.SignalLivePlot is not null); await Layout(); Save("space-warning");
            Require(model.SignalSpaceWarning && ((TextBlock)capture.FindName("SpaceSummary")).Text.Contains("500.00 MiB"), "Warning or space binding missing.");
            await Layout(940, 680); Save("space-warning-compact", 940, 680);
            Require(((PlotView)capture.FindName("LivePlot")).ActualHeight >= 180, "Small window collapses the live waveform.");
            var stopButton = (Button)capture.FindName("StopRecording");
            Require(stopButton.TransformToAncestor(root).Transform(new Point(0, stopButton.ActualHeight)).Y <= 680, "Stop action is not visible.");
            probe.Bytes = SignalStorageMonitor.ReserveBytes;
            await active.WaitAsync(TimeSpan.FromSeconds(10)); active = null;
            model.SelectedTab = 9; await Layout(); Save("controlled-stop");
            using (var reader = await SignalFileReader.OpenAsync(lowPath))
            {
                Require(reader.SampleCount > 0 && reader.Footer.Completion == SignalCompletion.Interrupted && reader.Footer.Message.Contains("保留阈值"), "Low-space reason or verified prefix missing.");
            }
            probe.Bytes = 500L * 1048576; var lostPath = Path.Combine(run, "probe-lost.mtsignal");
            active = model.StartSignalRecordingAsync(lostPath); await WaitUntil(() => model.SignalLivePlot is not null); probe.Fail = true;
            await active.WaitAsync(TimeSpan.FromSeconds(10)); active = null; model.SelectedTab = 9; await Layout(); Save("space-unavailable");
            using (var reader = await SignalFileReader.OpenAsync(lostPath)) Require(reader.Footer.Message.Contains("无法继续监测"), "Probe failure reason missing.");

            // Actual one-minute paced recording at the supported maximum rate, using the real filesystem space probe.
            soakModel = new MainWindowViewModel(provider) { UseSignalDemo = true, VoltageRate = "102400" };
            await soakModel.InitializeSignalWorkspaceAsync(Path.Combine(run, "soak-workspace.json")); window.DataContext = soakModel;
            var soakPath = Path.Combine(run, "paced-60s.mtsignal"); var wall = Stopwatch.StartNew();
            active = soakModel.StartSignalRecordingAsync(soakPath); await WaitUntil(() => soakModel.SignalLivePlot is not null);
            long initialHeap = 0, finalHeap = 0; int maxPoints = 0;
            for (var second = 1; second <= 60; second++)
            {
                var remaining = TimeSpan.FromSeconds(second) - wall.Elapsed;
                if (remaining > TimeSpan.Zero) await Task.Delay(remaining);
                Require(!active.IsCompleted, "Paced capture stopped unexpectedly: " + soakModel.ErrorMessage);
                await Layout(); var line = (LineSeries)soakModel.SignalLivePlot!.Series[0]; maxPoints = Math.Max(maxPoints, line.Points.Count);
                Require(line.Points.Count <= 3002 && line.Points[^1].X - line.Points[0].X <= 5, "Live preview is not bounded.");
                if (second is 10 or 30 or 60)
                {
                    var heap = GC.GetTotalMemory(true); heaps.Add(new { WallSeconds = wall.Elapsed.TotalSeconds, ManagedLiveBytes = heap });
                    if (second == 10) initialHeap = heap; if (second == 60) finalHeap = heap;
                    Console.WriteLine($"Paced capture: {second} s, {line.Points.Count} display points, managed live {heap} bytes.");
                }
                if (second == 10) Save("rolling-five-seconds");
                if (second == 30) { await Layout(940, 680); Save("rolling-compact", 940, 680); }
            }
            Require(finalHeap - initialHeap < 32L * 1048576, "Live managed memory continued growing beyond the bounded cache allowance.");
            var stopClock = Stopwatch.StartNew(); soakModel.StopSignalCommand.Execute(null);
            Require(soakModel.SignalCaptureState == "正在结束保存" && !soakModel.StopSignalCommand.CanExecute(null), "Manual finalizing state missing.");
            // Render synchronously to capture the user-visible state before the background completion is dispatched.
            root.UpdateLayout(); Save("finalizing");
            await active.WaitAsync(TimeSpan.FromSeconds(15)); active = null; stopClock.Stop(); wall.Stop();
            Require(!soakModel.HasError && soakModel.SignalCaptureState == "已保存", soakModel.ErrorMessage);
            soakModel.SelectedTab = 9; await Layout(); Save("saved");
            using var saved = await SignalFileReader.OpenAsync(soakPath);
            Require(saved.Footer.Completion == SignalCompletion.Stopped && saved.SampleCount >= 59 * 102400L, "Paced recording lost duration or completion status.");
            var last = await saved.ReadChannelAsync(0, saved.SampleCount - 1, 1);
            var t = (saved.SampleCount - 1) / saved.Header.ActualRateHz;
            Require(Math.Abs(last[0] - (.25 + Math.Sin(2 * Math.PI * 128 * t) + .4 * Math.Sin(2 * Math.PI * 320 * t))) < 1e-10, "Tail differs from the generated source.");
            Require(errors.Messages.Count == 0 && provider.OpenCalls == 0, string.Join(Environment.NewLine, errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new
            {
                Source = "Paced synthetic voltage and offscreen WPF; no NI calls or user workspace", PreflightBlocked = true,
                LowSpaceStopAndReopen = true, ProbeFailureStop = true, ManualStopAndFooter = true,
                RateHz = saved.Header.ActualRateHz, Samples = saved.SampleCount, FileBytes = new FileInfo(soakPath).Length,
                WallSeconds = wall.Elapsed.TotalSeconds, StopAndReopenMilliseconds = stopClock.Elapsed.TotalMilliseconds,
                MaxPreviewPointsPerChannel = maxPoints, ManagedMemoryObservations = heaps,
                ProcessPeakWorkingSet = Process.GetCurrentProcess().PeakWorkingSet64,
                BindingErrors = errors.Messages, Screenshots = screenshots
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal capture safeguards and paced one-minute recording passed: " + directory);
        }
        finally
        {
            model.StopSignalOperation(); soakModel?.StopSignalOperation();
            if (active is not null) await active;
            window.DataContext = null; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await model.FlushSignalWorkspaceAsync(); model.DisposeSignals();
            if (soakModel is not null) { await soakModel.FlushSignalWorkspaceAsync(); soakModel.DisposeSignals(); }
            model.NewProject(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);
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
        static async Task WaitUntil(Func<bool> ready)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (!ready()) await Task.Delay(20, timeout.Token);
        }
    }
    private sealed class CaptureValidationProbe : ISignalSpaceProbe
    {
        public long Bytes = 2L * 1024 * 1048576; public volatile bool Fail;
        public long AvailableBytes(string directory) => Fail ? throw new IOException("Injected probe failure") : Interlocked.Read(ref Bytes);
    }
    private sealed class CaptureNoHardware : IVoltageDeviceProvider
    {
        public int OpenCalls;
        public IReadOnlyList<VoltageDevice> GetDevices() => [];
        public IVoltageStream Open(VoltageCaptureSettings settings) { OpenCalls++; throw new IOException("NI devices are not used by this validation."); }
    }
}
