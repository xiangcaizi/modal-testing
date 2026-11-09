using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using OxyPlot.Axes;
using OxyPlot.Series;
using OxyPlot.Wpf;

internal static partial class Program
{
    private static async Task ValidateSignalWorkbench()
    {
        var directory = Path.GetFullPath("artifacts/validation/signal-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(directory);
        var hardware = new CaptureNoHardware();
        var model = new MainWindowViewModel(hardware) { UseSignalDemo = true };
        var errors = new BindingErrors();
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        var plots = new List<object>(); var screenshots = new List<string>(); Task? capture = null;
        var recording = Path.Combine(directory, "双通道 UI 验证.mtsignal");
        try
        {
            await model.InitializeSignalWorkspaceAsync(Path.Combine(directory, "workspace.json"));
            capture = model.StartSignalRecordingAsync(recording);
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
                while (model.SignalLivePlot is null || model.SignalLivePlot.Series.OfType<LineSeries>().First().Points.Last().X < 4)
                { Require(!capture.IsCompleted, model.ErrorMessage); await Task.Delay(50, timeout.Token); }
            await Layout(1200, 820);
            var captureView = Descendants(root).OfType<SignalCaptureView>().Single();
            Require(((FrameworkElement)window.FindName("ProjectToolbar")).Visibility == Visibility.Visible
                && ((FrameworkElement)window.FindName("SignalContextToolbar")).Visibility == Visibility.Visible,
                "Signal capture lost the persistent project toolbar or record context.");
            var values = model.SignalLivePlot!.Series.OfType<LineSeries>().Select(s => s.Points.ToArray()).ToArray();
            Require(model.SignalLivePlot.Axes.Count(a => a.Position == AxisPosition.Left) == 2, "Channels do not have independent axes.");
            model.SplitSignalChannels = false;
            Require(model.SignalLivePlot.Axes.Count(a => a.Position == AxisPosition.Left) == 1, "Overlay axis not restored.");
            Require(model.SignalLivePlot.Series.OfType<LineSeries>().Select((s, i) => s.Points.SequenceEqual(values[i])).All(v => v), "Display mode changed samples.");
            model.SplitSignalChannels = true;
            foreach (var size in new[] { (1200, 820), (940, 680), (900, 600), (760, 600) })
            {
                await Layout(size.Item1, size.Item2);
                CheckPlot((PlotView)captureView.FindName("LivePlot"), "capture", size, 150);
                Require(model.SignalLivePlot!.PlotArea.Height >= 100, "Live traces are compressed even though the plot control fits the window.");
                CheckAction((Button)captureView.FindName("StopRecording"), size);
                Save($"capture-{size.Item1}", size);
            }
            var fileDetails = (Expander)captureView.FindName("CaptureFileDetails");
            fileDetails.IsExpanded = true; await Layout(940, 680);
            var copyPath = Descendants(fileDetails).OfType<Button>().Single(b => Equals(b.Content, "复制路径"));
            CheckAction(copyPath, (940, 680)); Save("capture-file-details", (940, 680)); fileDetails.IsExpanded = false;
            model.StopSignalOperation(); await capture;
            Require(!model.HasError && model.HasSignalRecording, model.ErrorMessage);
            var originalHash = await Hash();
            model.SelectSignalRange(0, 2); await model.AnalyzeSignalAsync();
            Require(model.SignalResult is not null, model.ErrorMessage);
            var originalResult = model.SignalResult;
            await Layout(1200, 820);
            var analysis = Descendants(root).OfType<SignalAnalysisView>().Single();
            var tabs = (TabControl)analysis.FindName("ResultTabs");
            var selector = (ComboBox)analysis.FindName("PlotLayoutSelector");
            foreach (var size in new[] { (1200, 820), (940, 680), (900, 600), (760, 600) })
            {
                selector.SelectedIndex = 0; await Layout(size.Item1, size.Item2);
                var chart = (PlotView)analysis.FindName("FrequencyPlot");
                CheckPlot(chart, "analysis-auto", size, size.Item2 >= 680 ? 180 : 90);
                Require(chart.Model!.PlotArea.Height >= 100, "Frequency data area is too short in compact layout.");
                CheckAction((Button)analysis.FindName("ComputeSignal"), size);
                Save($"analysis-{size.Item1}", size);
            }
            ((Button)analysis.FindName("RecordDetailsToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Layout(940, 680);
            Require(((FrameworkElement)analysis.FindName("RecordDetailsPanel")).Visibility == Visibility.Visible, "Record details cannot be opened.");
            Save("analysis-record-details", (940, 680));
            ((Button)analysis.FindName("RecordDetailsToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            foreach (var layout in new[] { 1, 2, 3 })
            {
                selector.SelectedIndex = layout; await Layout(1200, 820);
                var time = (PlotView)analysis.FindName("TimePlot"); var frequency = (PlotView)analysis.FindName("FrequencyPlot");
                Require((time.Visibility == Visibility.Visible) == (layout != 3) && (frequency.Visibility == Visibility.Visible) == (layout != 2), "Plot switch did not show the requested chart.");
                Save("layout-" + layout, (1200, 820));
            }
            Require(ReferenceEquals(originalResult, model.SignalResult), "Layout changes recalculated or invalidated analysis.");
            ((Button)analysis.FindName("ReadoutsToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Layout(940, 680);
            var input = (TextBox)analysis.FindName("TimeCursorInput"); input.Text = "0.000244140625";
            var pin = Descendants(root).OfType<Button>().Single(b => Equals(b.Tag, "time-a")); pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (var i = 0; i < 50 && model.SignalTimeA is null; i++) await Task.Delay(10);
            Require(model.SignalTimeA?.Sample == 1, "Expanded cursor controls did not read the original sample.");
            var cursorSample = model.SignalTimeA?.Sample;
            Save("cursor-controls", (940, 680));
            ((Button)analysis.FindName("ReadoutsToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ((Button)analysis.FindName("ParametersToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Layout(940, 680);
            Require(((FrameworkElement)analysis.FindName("SettingsPane")).Visibility == Visibility.Visible, "Compact parameters cannot be reopened.");
            ((Button)analysis.FindName("ParametersToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            model.SelectSignalRange(0, 1); model.SignalRegionName = "A"; model.AddSignalRegion();
            model.SelectSignalRange(1, 2); model.SignalRegionName = "B"; model.AddSignalRegion(); await model.ComputeSignalRegionsAsync();
            tabs.SelectedIndex = 5; await Layout(940, 680);
            var regions = Descendants(root).OfType<SignalRegionsView>().Single(); ((ComboBox)regions.FindName("RegionPageSelector")).SelectedIndex = 3;
            await Layout(940, 680); CheckPlot((PlotView)regions.FindName("ComparisonPlot"), "comparison", (940, 680), 180);
            Require(((FrameworkElement)((Button)analysis.FindName("ComputeSignal")).Parent).Visibility == Visibility.Collapsed, "Single-region compute remains in comparison mode.");
            CheckAction((Button)regions.FindName("ComputeRegions"), (940, 680)); Save("comparison-compact", (940, 680));
            model.SelectedTab = 0; await Layout(1200, 820);
            Require(((FrameworkElement)window.FindName("ProjectToolbar")).Visibility == Visibility.Visible, "Modal toolbar did not return.");
            model.SelectedTab = 10; await Layout(940, 680);
            ((Button)window.FindName("NavigationToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Layout(940, 680);
            Require(((FrameworkElement)window.FindName("NavigationPane")).Visibility == Visibility.Visible, "Compact navigation cannot be opened.");
            ((Button)window.FindName("NavigationToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(hardware.OpenCalls == 0 && originalHash == await Hash(), "Hardware accessed or raw data changed.");
            Require(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new
            {
                Status = "passed", Source = "Actual offscreen WPF, synthetic source, isolated workspace", Screenshots = screenshots,
                PlotBounds = plots, RawHashUnchanged = true, HardwareCalls = hardware.OpenCalls,
                DisplayModesPreserveSamplesAndResults = true, CursorSample = cursorSample, BindingErrors = errors.Messages
            }, new JsonSerializerOptions { WriteIndented = true }));
            await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(directory)!, "latest-run.txt"), directory);
            Console.WriteLine("Signal workbench validation passed: " + directory);
        }
        finally
        {
            model.StopSignalOperation(); if (capture is not null) await capture;
            window.DataContext = null; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await model.FlushSignalWorkspaceAsync(); model.DisposeSignals(); model.NewProject(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);
        }
        async Task Layout(int width, int height)
        {
            root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        }
        void CheckPlot(PlotView plot, string name, (int Width, int Height) size, int minimumHeight)
        {
            var bounds = plot.TransformToAncestor(root).TransformBounds(new Rect(plot.RenderSize));
            Require(plot.Visibility == Visibility.Visible && bounds.Width >= 280 && bounds.Height >= minimumHeight && bounds.Bottom <= size.Height, $"{name} at {size}: plot bounds {bounds}.");
            plots.Add(new { Name = name, Width = size.Width, Height = size.Height, PlotWidth = bounds.Width, PlotHeight = bounds.Height, DataHeight = plot.Model?.PlotArea.Height });
        }
        void CheckAction(Button button, (int Width, int Height) size)
        {
            var bounds = button.TransformToAncestor(root).TransformBounds(new Rect(button.RenderSize));
            Require(bounds.Height >= 30 && bounds.Bottom <= size.Height && bounds.Left >= 0 && bounds.Right <= size.Width, "Action is outside viewport: " + button.Content);
        }
        void Save(string name, (int Width, int Height) size)
        {
            var bitmap = new RenderTargetBitmap(size.Width, size.Height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var path = Path.Combine(directory, name + ".png"); using var file = File.Create(path); encoder.Save(file); screenshots.Add(path);
        }
        async Task<string> Hash() { await using var file = File.OpenRead(recording); return Convert.ToHexString(await SHA256.HashDataAsync(file)); }
    }
}
