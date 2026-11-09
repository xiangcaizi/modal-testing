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
internal static class PackageVerification
{
    internal static async Task RunAsync(string outputDirectory)
    {
        if (!Path.IsPathFullyQualified(outputDirectory)) throw new ArgumentException("Verification output must be an absolute, new directory.");
        outputDirectory = Path.GetFullPath(outputDirectory);
        if (Directory.Exists(outputDirectory) || File.Exists(outputDirectory)) throw new IOException("Verification output already exists; nothing was changed.");
        Directory.CreateDirectory(outputDirectory);
        var errors = new PackageBindingErrors(); var previousLevel = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new PackageNoHardware(); var model = new MainWindowViewModel(hardware) { UseSignalDemo = true };
        var window = new MainWindow(model); var root = (FrameworkElement)window.Content; Task? capture = null;
        try
        {
            await model.InitializeSignalWorkspaceAsync(Path.Combine(outputDirectory, "workspace.json"));
            var recording = Path.Combine(outputDirectory, "synthetic.mtsignal");
            capture = model.StartSignalRecordingAsync(recording);
            await Task.Delay(TimeSpan.FromSeconds(4.5)); model.StopSignalOperation();
            await capture.WaitAsync(TimeSpan.FromSeconds(30)); capture = null;
            Check(!model.HasError && model.HasSignalRecording && model.SignalCaptureState == "已保存", model.ErrorMessage);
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
            await model.FlushSignalWorkspaceAsync();
            Check(errors.Messages.Count == 0 && hardware.Calls == 0, "Unexpected binding error or hardware access.");
            var report = new
            {
                Status = "passed", Version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3),
                ProcessPath = Environment.ProcessPath, BaseDirectory = AppContext.BaseDirectory,
                Runtime = RuntimeInformation.FrameworkDescription, RuntimeAssembly = typeof(object).Assembly.Location,
                WpfAssembly = typeof(Window).Assembly.Location, PlotAssembly = typeof(OxyPlot.PlotModel).Assembly.Location,
                PdfAssembly = typeof(PdfDocument).Assembly.Location, Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
                Source = "Explicit simulated signal; isolated verification workspace; offscreen WPF", HardwareCalls = hardware.Calls,
                RawUnchanged = true, CollectionRecomputed = true, CsvExported = true, PdfDependencyRendered = true,
                BandMeanSquare = model.SignalBandRows[0].MeanSquare, BindingErrors = errors.Messages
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
            if (capture is not null) { try { await capture.WaitAsync(TimeSpan.FromSeconds(30)); } catch (Exception error) { Console.Error.WriteLine(error.Message); } }
            window.DataContext = null; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await model.FlushSignalWorkspaceAsync(); model.DisposeSignals(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previousLevel;
        }
        async Task Layout()
        {
            root.Measure(new Size(1200, 820)); root.Arrange(new Rect(0, 0, 1200, 820)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        }
    }
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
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
