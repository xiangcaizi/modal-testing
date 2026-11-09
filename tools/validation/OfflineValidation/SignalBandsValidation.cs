using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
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

internal static partial class Program
{
    private static async Task ValidateSignalBands()
    {
        var directory = Path.GetFullPath("artifacts/validation/signal-bands"); Directory.CreateDirectory(directory);
        var run = Path.Combine(directory, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(run);
        var recording = Path.Combine(run, "two-tones.mtsignal");
        var header = new SignalHeader(Guid.NewGuid(), DateTimeOffset.UtcNow, SignalOrigin.Simulation, "Band validation", "TEST", 4096, 4096,
            [new("Input 1", "test/0", "V", "DC", 10, 0), new("Zero", "test/1", "V", "DC", 10, 0)]);
        await using (var writer = await SignalFileWriter.CreateAsync(recording, header))
        {
            for (var block = 0; block < 4; block++)
                await writer.AppendAsync(new(block * 4096L, Enumerable.Range(block * 4096, 4096).Select(i => new RawVoltageSample(
                    .25 + (i < 8192 ? 1 : 2) * (Math.Sin(2 * Math.PI * 128 * i / 4096) + .4 * Math.Sin(2 * Math.PI * 320 * i / 4096)), 0))));
            await writer.CompleteAsync(new(16384, DateTimeOffset.UtcNow, SignalCompletion.Stopped, "Two-tone PSD fixture"));
        }
        var rawHash = await Hash(recording); var errors = new BindingErrors();
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new CaptureNoHardware(); var model = new MainWindowViewModel(hardware); var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        var screenshots = new List<string>();
        try
        {
            await model.InitializeSignalWorkspaceAsync(Path.Combine(run, "workspace.json")); Require(await model.OpenSignalAsync(recording), model.ErrorMessage); await Layout();
            var analysis = Descendants(root).OfType<SignalAnalysisView>().Single(); ((TabItem)analysis.FindName("SignalRegionsTab")).IsSelected = true; await Layout();
            var view = Descendants(root).OfType<SignalRegionsView>().Single(); var pages = (ComboBox)view.FindName("RegionPageSelector");
            model.SelectSignalRange(0, 2); model.SignalRegionName = "参考工况"; model.AddSignalRegion();
            model.SelectSignalRange(2, 4); model.SignalRegionName = "对比工况"; model.AddSignalRegion();
            ((Button)view.FindName("ComputeRegions")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); while (model.IsBusy) await Task.Delay(10);
            await Layout(); Require(pages.SelectedIndex == 1, "Compute did not open band metrics.");
            ((TextBox)view.FindName("BandMinimum")).Text = "100"; ((TextBox)view.FindName("BandMaximum")).Text = "200"; await Layout(); Save("band-metrics");
            var first = model.SignalRegions[0].Result; var second = model.SignalRegions[1].Result;
            Require(model.SignalBandRows.Count == 2 && Math.Abs(model.SignalBandRows[0].MeanSquare - .5) < 1e-9, "Band mean square is incorrect.");
            Require(Math.Abs(model.SignalBandComparison!.Rows[0].Power.SharePercent!.Value - 100 * .5 / .58) < 1e-8, "Two-tone share incorrect.");
            Require(model.SignalBandRows[1].Change == "+100%", "Reference change incorrect.");
            var reference = (ComboBox)view.FindName("BandReference"); reference.SelectedIndex = 1; await Layout(); Save("reference-change");
            Require(model.SignalBandRows[0].Change == "-50%" && !Equals(reference.SelectionBoxItem, ""), "Reference binding is blank or wrong.");
            pages.SelectedIndex = 3; await Layout(); Save("band-overlay");
            Require(model.SignalComparisonPlot!.Annotations.Count == 1, "Band overlay missing.");
            await Layout(940, 680); Save("compact-overlay", 940, 680);
            var detail = new SignalComparisonWindow(model);
            try
            {
                var surface = (FrameworkElement)detail.Content;
                surface.Measure(new Size(900, 600)); surface.Arrange(new Rect(0, 0, 900, 600)); surface.UpdateLayout(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Save("expanded-spectrum", 900, 600, surface);
                Require(Descendants(surface).OfType<OxyPlot.Wpf.PlotView>().Single().ActualHeight >= 300, "Expanded spectrum does not have a readable plotting area.");
            }
            finally { detail.Close(); }
            var compute = (Button)view.FindName("ComputeRegions"); Require(compute.ActualHeight >= 30 && compute.TransformToAncestor(root).Transform(new Point(0, compute.ActualHeight)).Y <= 680, "Compact action offscreen.");
            pages.SelectedIndex = 1; await Layout(940, 680); Save("compact-band-inputs", 940, 680);
            ((FrameworkElement)view.FindName("BandTable")).BringIntoView(); await Layout(940, 680); Save("compact-band-table", 940, 680);
            model.SignalBandMaximum = "invalid"; await Layout(); ((FrameworkElement)view.FindName("BandErrorText")).BringIntoView(); await Layout(); Save("invalid-band");
            Require(model.SignalBandRows.Count == 0 && !model.CanExportSignalComparison && ReferenceEquals(first, model.SignalRegions[0].Result), "Invalid input reused stale metrics or damaged cached PSD.");
            model.SignalBandMaximum = ".2"; model.SignalBandMinimum = ".1"; await Layout(); Save("no-frequency-bins"); Require(model.SignalBandError.Contains("没有频点"), "Empty grid not explained.");
            model.SignalBandMaximum = "128.1"; model.SignalBandMinimum = "127.9"; await Layout(); Save("narrow-band"); Require(model.SignalBandStatus.Contains("少于三个"), "Narrow grid warning missing.");
            model.SignalBandMinimum = "100"; model.SignalBandMaximum = "200";
            var cachePreserved = ReferenceEquals(first, model.SignalRegions[0].Result) && ReferenceEquals(second, model.SignalRegions[1].Result);
            Require(cachePreserved, "Band editing recomputed or replaced the original PSD caches.");
            var set = Path.Combine(run, "bands.mtsignalset"); var csv = Path.Combine(run, "bands.csv");
            await model.SaveSignalRegionsAsync(set); await model.SaveSignalRegionsAsync(csv, true);
            Require((await File.ReadAllTextAsync(csv)).Contains("rms_change_from_reference"), "Band CSV missing.");
            model.SignalBandMinimum = "0"; await model.OpenSignalRegionsAsync(set); await model.ComputeSignalRegionsAsync(); await Layout(); Save("reopened-band");
            Require(model.SignalBandMinimum == "100" && model.SignalBandMaximum == "200" && model.SignalBandRows[0].Change == "-50%", "Collection changed band settings.");
            model.SignalSegmentLength = "2048"; pages.SelectedIndex = 0; await Layout(); ((FrameworkElement)view.FindName("SyncSpectrum")).BringIntoView(); await Layout(); Save("sync-preview");
            ((Button)view.FindName("SyncSpectrum")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Require(model.SignalRegions.All(r => r.Result is null), "Sync retained stale results.");
            await model.ComputeSignalRegionsAsync(); pages.SelectedIndex = 2; await Layout(); Save("full-statistics");
            Require(model.SignalRegions.All(r => r.Definition.Options.SegmentLength == 2048) && model.SignalBandRows.Count == 2, "Sync recomputation failed.");
            model.SelectedSignalRegion = model.SignalRegions[0]; model.RemoveSignalRegion(); model.SelectedSignalRegion = model.SignalRegions[0]; model.RemoveSignalRegion();
            model.SelectedSignalChannel = 1; model.SelectSignalRange(0, 2); model.SignalRegionName = "零信号 A"; model.AddSignalRegion();
            model.SelectSignalRange(2, 4); model.SignalRegionName = "零信号 B"; model.AddSignalRegion(); await model.ComputeSignalRegionsAsync(); pages.SelectedIndex = 1; await Layout(); Save("zero-reference");
            Require(model.SignalBandRows.All(r => r.Change.Contains("为零") && r.Share.Contains("为零")), "Zero denominator not explicit.");
            Require(rawHash == await Hash(recording) && hardware.OpenCalls == 0, "Raw data or hardware changed.");
            Require(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new
            {
                Source = "Two-tone and zero synthetic signals; actual offscreen WPF; no NI or user workspace",
                BandMeanSquare = .5, ExpectedSharePercent = 100 * .5 / .58, ReferenceRmsChangePercent = 100,
                CachePreserved = cachePreserved, CollectionRecomputed = true,
                InvalidAndEmptyAndNarrowBands = true, ZeroReferenceExplicit = true, SyncAtomic = true, RawHashUnchanged = true,
                BindingErrors = errors.Messages, Screenshots = screenshots
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal band validation passed: " + directory);
        }
        finally
        {
            window.DataContext = null; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); await model.FlushSignalWorkspaceAsync();
            model.DisposeSignals(); model.NewProject(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);
        }
        async Task Layout(int width = 1200, int height = 820)
        {
            root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        }
        void Save(string name, int width = 1200, int height = 820, FrameworkElement? surface = null)
        {
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(surface ?? root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var path = Path.Combine(directory, name + ".png"); using var file = File.Create(path); encoder.Save(file); screenshots.Add(path);
        }
        static async Task<string> Hash(string path) { await using var file = File.OpenRead(path); return Convert.ToHexString(await SHA256.HashDataAsync(file)); }
    }
}
