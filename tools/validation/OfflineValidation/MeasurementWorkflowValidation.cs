using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.TestSupport;
using OxyPlot.Wpf;

internal static partial class Program
{
    private static async Task ValidateMeasurementWorkflow()
    {
        var output = Path.GetFullPath("artifacts/validation/measurement-workflow/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var oldLevel = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var provider = new LiveImpactHardwareFixture();
        var vm = new MainWindowViewModel(provider) { VoltageRate = "1024", LiveImpactLength = "1024", LiveImpactPreTrigger = "64" };
        var window = new MainWindow(vm) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -32000, Top = -32000, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize };
        var root = (FrameworkElement)window.Content; var images = new List<string>(); var plotHeights = new List<object>();
        try
        {
            window.Show();
            await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, "workspace.json"));
            await vm.RefreshVoltageDevicesAsync();
            vm.ApplySignalSetup(new(vm.SignalCaptureSetup.Id, vm.SignalCaptureSetup.Revision + 1,
                provider.Data.Header.Configuration!.Setup.Channels.Select((c, i) => c with { InputChannel = $"fixture/ai{i}" }).ToArray()));
            vm.SignalCaptureMode = 1; vm.SelectedTab = 9;
            await Render("capture", 1200, 820); await Render("capture-small", 760, 600);
            var capture = Descendants(root).OfType<SignalCaptureView>().Single();
            Require(((ComboBox)capture.FindName("ImpactResolution")).SelectedValue is 1024, "Resolution selection did not reflect the saved sample length.");
            await vm.StartSignalRecordingAsync(Path.Combine(output, "本次测量.mtsignal"));
            Require(vm.FrequencyTransferEditor is { HasResults: true }, vm.ErrorMessage);
            var editor = vm.FrequencyTransferEditor!;
            foreach (var (width, height) in new[] { (1200, 820), (940, 680), (760, 600) })
            {
                await Render("frequency-" + width, width, height);
                var view = Descendants(root).OfType<FrequencyWorkspaceView>().Single();
                var transfer = (SignalTransferView)view.FindName("TransferWorkspace");
                var plot = (PlotView)transfer.FindName("TransferPlot");
                var next = (Button)view.FindName("EnterModalAnalysis");
                Require(Descendants(transfer).OfType<CheckBox>().Single(c => Equals(c.Content, "拖动选频")).IsEnabled,
                    "Frequency selection did not become available after automatic computation.");
                plotHeights.Add(new { width, height, PlotHeight = plot.ActualHeight });
                Require(plot.IsVisible && plot.ActualHeight >= 150, $"Frequency plot is too small at {width}: {plot.ActualHeight}.");
                Require(next.IsVisible && next.IsEnabled && next.TransformToAncestor(root).Transform(new Point(next.ActualWidth, next.ActualHeight)).Y <= height,
                    "The next step is outside the window or disabled.");
            }
            editor.ResultIndex = 1; vm.EnterModalFromFrequency();
            Require(vm.CurrentSignalTransfer!.Spectrum.Fingerprint == editor.Results[1].Fingerprint, "Wrong response passed into modal analysis.");
            Require(vm.SelectedMeasurement!.DisplayLabel.Contains("本次测量"), "Measurement label lost its recording.");
            vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced);
            await Render("modal-ready", 1200, 820); await Render("modal-ready-small", 760, 600);
            var modal = Descendants(root).OfType<ModalAnalysisView>().Single();
            Require(((FrameworkElement)modal.FindName("SingleVersionsNavigation")).Visibility == Visibility.Collapsed, "Version comparison is still in the normal workflow.");
            Require(!((Expander)modal.FindName("IdentificationDetails")).IsExpanded, "Identification notes are expanded by default.");
            var project = Path.Combine(output, "测量.mtproj"); Require(await vm.SaveProjectAsync(project), vm.ErrorMessage);
            Require(await vm.OpenProjectAsync(project), vm.ErrorMessage);
            Require(vm.SelectedMeasurement!.DisplayLabel.Contains("本次测量"), "Reopened measurement label lost its recording.");
            vm.SelectedTab = 10; await Render("postprocess", 1200, 820);
            var signal = Descendants(root).OfType<SignalAnalysisView>().Single();
            Require(((FrameworkElement)signal.FindName("SignalRegionsTab")).Visibility == Visibility.Collapsed, "Cross-record comparison is still offered.");
            ((TabControl)signal.FindName("ResultTabs")).SelectedIndex = 2;
            await Render("quality-small", 760, 600);
            Require(!((FrameworkElement)signal.FindName("BackgroundSpectrum")).IsVisible, "A legacy baseline plot remains visible.");
            Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { PlotSizes = plotHeights,
                BindingErrors = errors.Messages, SelectedResponse = editor.ResultIndex, Reopened = true, Screenshots = images }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Measurement workflow validation passed: " + output);
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = oldLevel; }
        async Task Render(string name, int width, int height)
        {
            window.Width = width; window.Height = height; root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); image.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
            var path = Path.Combine(output, name + ".png"); using var stream = File.Create(path); encoder.Save(stream); images.Add(path);
        }
    }
}
