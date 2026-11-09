using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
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
using ModalTesting.Storage.Signals;

internal static partial class Program
{
    private static async Task ValidateSignalRegions()
    {
        var directory = Path.GetFullPath("artifacts/validation/signal-regions"); Directory.CreateDirectory(directory);
        var run = Path.Combine(directory, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(run);
        var recording = Path.Combine(run, "regions.mtsignal");
        var header = new SignalHeader(Guid.NewGuid(), DateTimeOffset.UtcNow, SignalOrigin.Simulation, "Region validation", "TEST", 4096, 4096,
            [new("Input 1", "test/0", "V", "DC", 10, 0), new("Input 2", "test/1", "V", "DC", 10, 0)]);
        await using (var writer = await SignalFileWriter.CreateAsync(recording, header))
        {
            for (var block = 0; block < 8; block++)
                await writer.AppendAsync(new(block * 4096L, Enumerable.Range(block * 4096, 4096).Select(i =>
                    new RawVoltageSample((i >= 24576 ? 12 : i is >= 8192 and < 16384 ? 2 : 1) * Math.Sin(2 * Math.PI * (i >= 16384 ? 320 : 128) * i / 4096), 0))));
            await writer.CompleteAsync(new(32768, DateTimeOffset.UtcNow, SignalCompletion.Stopped, "Synthetic regions"));
        }
        var original = await Hash(recording); var errors = new BindingErrors();
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var screenshots = new List<string>(); var hardware = new CaptureNoHardware(); var model = new MainWindowViewModel(hardware);
        var second = new MainWindowViewModel(hardware); var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        try
        {
            var workspace = Path.Combine(run, "workspace.json"); await model.InitializeSignalWorkspaceAsync(workspace);
            Require(await model.OpenSignalAsync(recording), model.ErrorMessage); await Layout();
            var view = Descendants(root).OfType<SignalAnalysisView>().Single();
            ((TabItem)view.FindName("SignalRegionsTab")).IsSelected = true; await Layout();
            var regions = Descendants(root).OfType<SignalRegionsView>().Single();
            Add("启动", 0, 2); Add("稳定", 2, 4); await Layout(); Save("named-regions");
            var compute = (Button)regions.FindName("ComputeRegions"); compute.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            while (model.IsBusy) await Task.Delay(10);
            Require(!model.HasError && model.SignalComparisonRows.Count == 2, model.ErrorMessage);
            var first = model.SignalRegions[0]; var secondResult = model.SignalRegions[1].Result!;
            Require(Math.Abs(first.Rms!.Value - Math.Sqrt(.5)) < 1e-9 && Math.Abs(model.SignalRegions[1].Rms!.Value / first.Rms.Value - 2) < 1e-9, "RMS ratio incorrect.");
            Require(Math.Abs(secondResult.Spectrum[128].PowerDensity / first.Result!.Spectrum[128].PowerDensity - 4) < 1e-9, "PSD ratio incorrect.");
            ((ComboBox)regions.FindName("RegionPageSelector")).SelectedIndex = 2;
            ((FrameworkElement)regions.FindName("ComparisonTable")).BringIntoView(); await Layout(); Save("statistics-comparison");
            ((ComboBox)regions.FindName("RegionPageSelector")).SelectedIndex = 3;
            ((FrameworkElement)regions.FindName("ComparisonPlot")).BringIntoView(); await Layout(); Save("psd-comparison");
            ((ComboBox)regions.FindName("ComparisonCurve")).SelectedIndex = 0; await Layout(); Save("fft-comparison");
            await Layout(940, 680); ((FrameworkElement)regions.FindName("ComparisonPlot")).BringIntoView(); await Layout(940, 680); Save("compact-comparison", 940, 680);
            Require(compute.IsEnabled && compute.ActualHeight >= 30 && compute.TransformToAncestor(root).Transform(new Point(0, compute.ActualHeight)).Y <= 680, "Compact compare action offscreen.");
            model.SelectedSignalRegion = first; var cached = first.Result;
            Require(ReferenceEquals(cached, model.SignalResult), "Selected region cache not restored.");
            model.SignalSegmentLength = "2048"; model.UpdateSignalRegion(); await Layout();
            ((ComboBox)regions.FindName("RegionPageSelector")).SelectedIndex = 2;
            ((FrameworkElement)regions.FindName("ComparisonStatus")).BringIntoView(); await Layout(); Save("settings-mismatch");
            Require(!model.CanComputeSignalRegions && model.SignalComparisonPlot is null, "Mismatched parameters were compared.");
            model.SignalSegmentLength = "4096"; model.UpdateSignalRegion();
            var cancelled = model.ComputeSignalRegionsAsync(); model.StopSignalOperation(); await cancelled;
            Require(first.Result is null && ReferenceEquals(secondResult, model.SignalRegions[1].Result), "Cancelled batch published partial results.");
            await model.ComputeSignalRegionsAsync();
            var set = Path.Combine(run, "regions.mtsignalset"); await model.SaveSignalRegionsAsync(set);
            var csv = Path.Combine(run, "comparison.csv"); await model.SaveSignalRegionsAsync(csv, true);
            Require(File.Exists(set) && (await File.ReadAllTextAsync(csv)).Contains("frequency_Hz"), "Comparison output missing.");
            await model.OpenSignalRegionsAsync(set); ((ComboBox)regions.FindName("RegionPageSelector")).SelectedIndex = 0; await Layout();
            ((FrameworkElement)regions.FindName("RegionTable")).BringIntoView(); await Layout(); Save("reopened-parameters");
            Require(model.SignalRegions.Count == 2 && model.SignalRegions.All(r => r.Result is null), "Collection restored a stale numerical cache.");
            await model.ComputeSignalRegionsAsync(); Require(Math.Abs(model.SignalRegions[0].Rms!.Value - Math.Sqrt(.5)) < 1e-9, "Recalculation changed RMS.");
            var missing = JsonNode.Parse(await File.ReadAllTextAsync(set))!; missing["recordingFile"] = "moved-away.mtsignal";
            var missingSet = Path.Combine(run, "missing.mtsignalset"); await File.WriteAllTextAsync(missingSet, missing.ToJsonString());
            await model.OpenSignalRegionsAsync(missingSet); await Layout(); Save("missing-recording");
            Require(model.HasPendingSignalCollection && model.SignalComparisonRows.Count == 2, "Missing file damaged active regions.");
            await model.RelinkSignalCollectionAsync(recording); Require(!model.HasPendingSignalCollection, model.ErrorMessage);
            await model.FlushSignalWorkspaceAsync(); var saved = await File.ReadAllBytesAsync(workspace);
            await second.InitializeSignalWorkspaceAsync(workspace); Require(second.IsSignalWorkspaceReadOnly && second.SignalRegions.Count == 2, "Second instance did not restore regions safely.");
            second.RemoveSignalRegion(); await second.FlushSignalWorkspaceAsync(); var after = await File.ReadAllBytesAsync(workspace);
            Require(saved.SequenceEqual(after), "Second instance replaced workspace.");
            Require(original == await Hash(recording), "Raw recording modified.");

            // Accelerated one-hour sample coverage; this is not a real-time hardware endurance run.
            var longPath = Path.GetFullPath("artifacts/validation/signals/one-hour-analytical.mtsignal");
            if (!File.Exists(longPath))
            {
                longPath = Path.Combine(run, "one-hour.mtsignal");
                using var source = new DemoSignalSource(4096, false, 14745600);
                await using var writer = await SignalFileWriter.CreateAsync(longPath, source.Header);
                await foreach (var block in source.ReadAsync()) await writer.AppendAsync(block);
                await writer.CompleteAsync(new(14745600, DateTimeOffset.UtcNow, SignalCompletion.SourceEnded, "Accelerated sample coverage"));
            }
            var longHash = await Hash(longPath); Require(await model.OpenSignalAsync(longPath), model.ErrorMessage); await Layout();
            var channels = (ComboBox)view.FindName("ChannelSelector");
            Require(channels.SelectedIndex == model.SelectedSignalChannel && channels.SelectedIndex >= 0 && !Equals(channels.SelectionBoxItem, ""), "Channel label blank after switching records.");
            Add("记录开头", 0, 2); Add("十分钟", 600, 602); Add("三十分钟", 1800, 1802); Add("记录末尾", 3598, 3600);
            var timer = Stopwatch.StartNew(); await model.ComputeSignalRegionsAsync(); var elapsed = timer.Elapsed.TotalMilliseconds;
            Require(model.SignalComparisonRows.Count == 4, model.ErrorMessage);
            Require(model.SignalRegions.All(r => r.Result is { } result && result.Waveform.Count <= 3000 && result.Spectrum.Count == 2049), "Unbounded region results.");
            ((ComboBox)regions.FindName("RegionPageSelector")).SelectedIndex = 3;
            await Layout(); ((FrameworkElement)regions.FindName("ComparisonPlot")).BringIntoView(); await Layout(); Save("long-record-four-regions");
            Require(longHash == await Hash(longPath), "Long raw recording changed.");
            Require(hardware.OpenCalls == 0 && errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new
            {
                Source = "Synthetic signals and offscreen WPF; no NI, user workspace or real-time one-hour run",
                RmsAmplitudeRatio = 2, PsdRatio = 4, RestoredCacheOnSelection = true, CancelledBatchAtomic = true,
                CollectionRecomputed = true, MissingRecordingPreservedCurrent = true, SecondInstanceProtected = true,
                RawHashesUnchanged = true, LongRecordBytes = new FileInfo(longPath).Length, LongRecordRegions = 4,
                FourRegionsComputeMilliseconds = elapsed, ProcessLifetimePeakWorkingSetBytes = Process.GetCurrentProcess().PeakWorkingSet64,
                BindingErrors = errors.Messages, Screenshots = screenshots
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal regions validation passed: " + directory);

            void Add(string name, double start, double end)
            {
                model.SelectSignalRange(start, end); ((TextBox)regions.FindName("RegionName")).Text = name;
                Require(model.CanAddSignalRegion, model.SignalRegionEditHint);
                ((Button)regions.FindName("AddRegion")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
        }
        finally
        {
            window.DataContext = null; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await model.FlushSignalWorkspaceAsync(); model.DisposeSignals(); second.DisposeSignals(); model.NewProject(); window.Close();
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
