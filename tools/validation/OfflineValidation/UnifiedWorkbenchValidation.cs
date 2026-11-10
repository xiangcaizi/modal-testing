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
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;

internal static partial class Program
{
    private static async Task ValidateUnifiedWorkbench(string recording)
    {
        var output = Path.GetFullPath("artifacts/validation/unified-workbench"); Directory.CreateDirectory(output);
        var bindingErrors = new BindingErrors();
        PresentationTraceSources.DataBindingSource.Listeners.Add(bindingErrors);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var model = new MainWindowViewModel(hardware);
        var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        var hashBefore = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(recording)));
        try
        {
            Require(window.Icon is not null, "Window icon missing.");
            await model.InitializeSignalWorkspaceAsync(Path.Combine(output, "isolated-workspace.json"));
            model.SelectedTab = 9;
            await Render(root, "capture-1200", 1200, 820);
            var navigation = (ListBox)window.FindName("PageNavigation");
            Require(navigation.Items.OfType<ListBoxItem>().Where(i => i.Visibility == Visibility.Visible)
                .All(i => i.Tag is not (1 or 5)), "Legacy pages must stay hidden in an empty project.");
            var capture = Descendants(root).OfType<SignalCaptureView>().Single();
            Require(!Descendants(capture).OfType<ComboBox>().Any(c => c.ItemsSource is IReadOnlyList<InputCoupling>), "Global coupling selector remains.");
            Require(!Descendants(capture).OfType<CheckBox>().Any(c => c.Content?.ToString()?.Contains("演示") == true), "Demo selector remains.");
            Require(!((Button)capture.FindName("StartRecording")).IsEnabled, "No hardware should disable recording.");
            await Render(root, "capture-compact", 900, 680);
            Require(await model.OpenSignalAsync(recording), model.ErrorMessage);
            using var reader = await SignalFileReader.OpenAsync(recording);
            var overview = reader.Overview(0);
            var quarters = Enumerable.Range(0, 4).Select(q => overview.Count(p => p.Seconds >= q*reader.DurationSeconds/4 && p.Seconds < (q+1)*reader.DurationSeconds/4)).ToArray();
            Require(quarters.Max()-quarters.Min() <= 3, "Overview density differs across time quarters.");
            model.SelectedTab = 10;
            await model.RefreshSignalViewportAsync(0, reader.DurationSeconds, 850);
            await Render(root, "record-overview-1200", 1200, 820);
            await Render(root, "record-overview-compact", 900, 680);
            await model.RefreshSignalViewportAsync(20, 20.02, 850);
            Require(model.SignalWaveformDetail.Contains("原始样本"), "Zoom did not restore individual samples.");
            await Render(root, "record-samples", 1200, 820);
            var setup = reader.Header.Configuration!.Setup;
            var editor = new SignalSetupEditorModel(setup, reader.Header.Channels.Select(c => c.PhysicalChannel).ToArray(),
                ["Dev1/ai0", "Dev1/ai1", "Dev1/ai2", "Dev1/ai3"], iepeCurrentAmps: .0021, inputRangeVolts: 10);
            var setupWindow = new SignalSetupWindow(editor);
            await Render((FrameworkElement)setupWindow.Content, "channels-1140", 1100, 760);
            await Render((FrameworkElement)setupWindow.Content, "channels-compact", 700, 600);
            setupWindow.DataContext = null; setupWindow.Close();
            Require(bindingErrors.Messages.Count == 0, string.Join("\n", bindingErrors.Messages));
            Require(hardware.Calls == 0, "Read-only verification accessed hardware.");
            var hashAfter = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(recording)));
            Require(hashBefore == hashAfter, "Original recording changed.");
            var report = new { Passed = true, Version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3),
                Recording = recording, Sha256 = hashAfter, Samples = reader.SampleCount, DurationSeconds = reader.DurationSeconds,
                OverviewPoints = overview.Count, PointsByQuarter = quarters, HardwareCalls = hardware.Calls,
                RawUnchanged = true, IconLoaded = true, LegacyNavigationHidden = true, GlobalCouplingRemoved = true,
                DemoEntryRemoved = true, ZoomRestoresSamples = true, BindingErrors = bindingErrors.Messages };
            await File.WriteAllTextAsync(Path.Combine(output, "validation.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine(JsonSerializer.Serialize(report));
        }
        finally
        {
            window.DataContext = null; await model.FlushSignalWorkspaceAsync(); model.DisposeSignals(); model.NewProject(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingErrors);
        }
        async Task Render(FrameworkElement content, string name, int width, int height)
        {
            content.Measure(new Size(width, height)); content.Arrange(new Rect(0, 0, width, height)); content.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); content.UpdateLayout();
            var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            var backdrop = new DrawingVisual();
            using (var drawing = backdrop.RenderOpen()) drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(243,245,248)), null, new Rect(0, 0, width, height));
            image.Render(backdrop); image.Render(content);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
            using var file = File.Create(Path.Combine(output, name + ".png")); png.Save(file);
        }
    }
    private sealed class UnifiedNoHardware : IVoltageDeviceProvider
    {
        public int Calls;
        public IReadOnlyList<VoltageDevice> GetDevices() { Calls++; throw new InvalidOperationException("No hardware access authorized."); }
        public IVoltageStream Open(VoltageCaptureSettings settings) { Calls++; throw new InvalidOperationException("No hardware access authorized."); }
    }
}
