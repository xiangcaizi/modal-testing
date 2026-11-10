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
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateSignalBackground()
    {
        var output = Path.GetFullPath("artifacts/validation/signal-background/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var oldLevel = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var model = new MainWindowViewModel(hardware);
        var window = new MainWindow(model) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -32000, Top = -32000, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize };
        var root = (FrameworkElement)window.Content; var images = new List<string>(); var evidence = new List<object>();
        try
        {
            window.Show(); var setup = SignalFixture.Setup();
            var baseline = await Record("静置基线", .001); var current = await Record("对比记录", .0005);
            await model.OpenSignalAsync(baseline); await model.AnalyzeSignalAsync(); model.SetBackgroundReference();
            await model.OpenSignalAsync(current); await model.AnalyzeSignalAsync();
            Require(model.BackgroundComparison is { Compatible: true }, model.BackgroundSummary);
            Require(Math.Abs(model.BackgroundComparison!.AcRmsChangePercent!.Value + 50) < 1e-8, "Analytical reduction failed.");
            await Render("comparison-wide", 1200, 820);
            var view = Descendants(root).OfType<SignalAnalysisView>().Single();
            ((TabItem)view.FindName("SignalQualityTab")).IsSelected = true;
            await Render("quality-wide", 1200, 820); await Render("quality-compact", 760, 600);
            ((FrameworkElement)view.FindName("BackgroundSpectrum")).BringIntoView(); await Render("spectrum-compact", 760, 600);
            model.SignalSegmentLength = "2048"; await model.AnalyzeSignalAsync();
            ((Expander)view.FindName("BackgroundConditions")).IsExpanded = true;
            ((FrameworkElement)view.FindName("BackgroundConditions")).BringIntoView(); await Render("mismatched-settings", 900, 680);
            Require(model.BackgroundComparison is { Compatible: false, AcRmsChangePercent: null }, "Incompatible conditions yielded a percentage.");
            model.BackgroundMinimum = "-"; await Render("invalid-band", 760, 600);
            Require(!model.CanExportBackground && model.BackgroundComparison is null, "Invalid band retained old diagnostic.");
            model.BackgroundMinimum = "47";

            // User recordings are read only; outputs and archives belong exclusively to this validation run.
            var oldRaw = Path.GetFullPath("artifacts/human_test/通道对调静置-重试.mtsignal");
            var newRaw = Path.GetFullPath("artifacts/human_test/通道对调静置-换线.mtsignal");
            if (File.Exists(oldRaw) && File.Exists(newRaw))
            {
                var hashes = new[] { await HashFile(oldRaw), await HashFile(newRaw) };
                await model.OpenSignalAsync(oldRaw); LastTen(); await model.AnalyzeSignalAsync(); model.SetBackgroundReference();
                await model.OpenSignalAsync(newRaw); LastTen(); await model.AnalyzeSignalAsync();
                Require(model.BackgroundMetrics is not null, model.BackgroundError);
                await model.SaveSignalOutputAsync(Path.Combine(output, "hardware-background-comparison.csv"), "background"); Require(!model.HasError, model.ErrorMessage);
                ((Expander)view.FindName("BackgroundConditions")).IsExpanded = false;
                ((FrameworkElement)view.FindName("SetBackground")).BringIntoView(); await Render("hardware-recordings", 1200, 820);
                ((FrameworkElement)view.FindName("BackgroundSpectrum")).BringIntoView(); await Render("hardware-psd", 1200, 820);
                var project = Path.Combine(output, "background.mtproj"); Require(await model.SaveProjectAsync(project), model.ErrorMessage);
                Require(await model.OpenProjectAsync(project), model.ErrorMessage); await model.LoadBackgroundReferenceAsync(); Require(!model.HasError, model.ErrorMessage);
                Require(hashes[0] == await HashFile(oldRaw) && hashes[1] == await HashFile(newRaw), "Original hardware recording changed.");
                evidence.Add(new { Sources = new[] { oldRaw, newRaw }, OriginalSha256 = hashes, RawUnchanged = true,
                    Metrics = model.BackgroundMetrics, Comparison = model.BackgroundComparison });
            }
            Require(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages)); Require(hardware.Calls == 0, "Hardware was called.");
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new
            { AnalyticalReductionPercent = -50, HardwareCalls = hardware.Calls, BindingErrors = errors.Messages, Evidence = evidence, Screenshots = images }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Background validation passed: " + output);

            async Task<string> Record(string name, double amplitude)
            {
                var path = Path.Combine(output, name + ".mtsignal");
                await using var writer = await SignalFileWriter.CreateAsync(path, SignalFixture.Header().WithSetup(setup));
                for (var start = 0; start < 8192; start += 4096)
                    await writer.AppendAsync(new RawVoltageBlock(start, Enumerable.Range(start, 4096).Select(i =>
                        new RawVoltageSample(amplitude * Math.Sin(2 * Math.PI * 50 * i / 4096), .0002 * Math.Sin(2 * Math.PI * 64 * i / 4096)))));
                await writer.CompleteAsync(new(8192, DateTimeOffset.UtcNow, SignalCompletion.Stopped, "Analytical validation fixture")); return path;
            }
            void LastTen()
            {
                var end = double.Parse(model.SignalEndSeconds, System.Globalization.CultureInfo.InvariantCulture);
                model.SignalStartSeconds = (end - 10).ToString("G17", System.Globalization.CultureInfo.InvariantCulture);
                model.SignalSegmentLength = "4096"; model.SelectedSignalChannel = 0;
            }
        }
        finally
        {
            window.DataContext = null; model.NewProject(); model.DisposeSignals(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = oldLevel;
        }
        async Task Render(string name, int width, int height)
        {
            window.Width = width; window.Height = height;
            root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
            var file = Path.Combine(output, name + ".png"); using var stream = File.Create(file); png.Save(stream); images.Add(file);
        }
        static async Task<string> HashFile(string path)
        { await using var file = File.OpenRead(path); return Convert.ToHexString(await SHA256.HashDataAsync(file)); }
    }
}
