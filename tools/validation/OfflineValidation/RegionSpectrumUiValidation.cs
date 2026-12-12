using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using OxyPlot;
using OxyPlot.Series;

internal static partial class Program
{
    private static async Task PrepareRegionSpectra(MainWindowViewModel vm, string recording)
    {
        Require(await vm.OpenSignalAsync(recording), vm.ErrorMessage); vm.SelectedTab = 10; vm.SelectedSignalChannel = 1;
        vm.SignalSegmentLength = "4096"; vm.SignalOverlap = 50; vm.SignalRemoveMean = true;
        vm.SignalWindow = vm.SignalWindows.Single(w => w.Kind == SignalWindow.Hann);
        foreach (var item in new[] { ("前段", 0d, 8d), ("后段", 8d, 12d) })
        {
            vm.SelectSignalRange(item.Item2, item.Item3); vm.SignalRegionName = item.Item1;
            Require(vm.CanAddSignalRegion, vm.SignalRegionEditHint); vm.AddSignalRegion();
        }
        await vm.ComputeSignalRegionsAsync(); Require(vm.SignalComparisonPlot is not null && !vm.HasError, vm.ErrorMessage);
        vm.SignalBandMinimum = "60"; vm.SignalBandMaximum = "200";
        Require(Math.Abs(vm.SignalBandRows[0].MeanSquare - .02) < 1e-9 && Math.Abs(vm.SignalBandRows[1].MeanSquare - .025) < 1e-9, "Region PSD power differs from analytical tones");
    }

    private static async Task ValidateRegionSpectrumView()
    {
        var output = Path.GetFullPath("artifacts/validation/region-spectrum/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var raw = await ManualSignal(Path.Combine(output, "teaching.mtsignal"), false); var hash = await Hash(raw);
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var window = new MainWindow(vm) { Left = -32000, Top = -32000, Width = 1200, Height = 820,
            WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
        var images = new List<string>();
        try
        {
            window.Show(); await PrepareRegionSpectra(vm, raw); await Idle(window);
            var analysis = Descendants(window).OfType<SignalAnalysisView>().Single();
            ((TabItem)analysis.FindName("SignalRegionsTab")).IsSelected = true;
            await Idle(window);
            var view = Descendants(window).OfType<SignalRegionsView>().Single();
            ((ComboBox)view.FindName("RegionPageSelector")).SelectedIndex = 3; await Idle(window);
            var selector = (ComboBox)view.FindName("ComparisonCurve"); var plot = (OxyPlot.Wpf.PlotView)view.FindName("ComparisonPlot");
            foreach (var width in new[] { 1200, 760 })
            {
                window.Width = width; window.Height = width == 1200 ? 820 : 640; await Idle(window);
                vm.SignalComparisonPlot!.Axes[0].Zoom(60, 200);
                foreach (var kind in new[] { 0, 1, 2 })
                {
                    selector.SelectedIndex = kind; await Idle(window);
                    Require(plot.Model.Axes[0].ActualMinimum == 60 && plot.Model.Axes[0].ActualMaximum == 200, "Selector discarded frequency view");
                    var line = (LineSeries)plot.Model.Series[0]; var point = line.Points.MaxBy(p => p.Y);
                    var hit = line.GetNearestPoint(line.Transform(point), false)!;
                    Require(hit.Text.Contains("前段") && hit.Text.Contains("Hz") && hit.Text.Contains(kind == 0 ? "FFT 幅值" : kind == 1 ? "功率谱:" : "功率谱密度"), "Readout missing name or quantity");
                    ((IPlotView)plot).ShowTracker(hit); await Idle(window);
                    var text = Descendants(plot).OfType<TextBlock>().Single(t => t.IsVisible && t.Text.Trim() == hit.Text.Trim());
                    Require(Inside(text, window) && Inside((Button)view.FindName("ResetComparisonZoom"), window), "Compact controls/readout clipped");
                    await Save(window, $"main-{width}-{kind}"); ((IPlotView)plot).HideTracker();
                    var snapshot = new SignalComparisonWindow(vm) { Left = -32000, Top = -32000, Width = width, Height = 640,
                        WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
                    try
                    {
                        snapshot.Show(); await Idle(snapshot); var copy = Descendants(snapshot).OfType<OxyPlot.Wpf.PlotView>().Single();
                        Require(copy.Model.Axes[0].ActualMinimum == 60 && copy.Model.Axes[0].ActualMaximum == 200, "Snapshot lost view");
                        await Save(snapshot, $"snapshot-{width}-{kind}");
                        var reset = Descendants(snapshot).OfType<Button>().Single(b => b.Name == "ResetComparisonZoom"); Require(Inside(reset, snapshot), "Snapshot reset clipped");
                        reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle(snapshot);
                        Require(copy.Model.Axes[0].ActualMinimum <= 0 && plot.Model.Axes[0].ActualMinimum == 60, "Snapshot reset changed source");
                    }
                    finally { snapshot.Close(); }
                }
                ((Button)view.FindName("ResetComparisonZoom")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle(window);
                Require(plot.Model.Axes[0].ActualMinimum <= 0, "Main reset failed");
            }
            Require(await Hash(raw) == hash && hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            File.WriteAllText(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", HardwareCalls = hardware.Calls,
                BindingErrors = errors.Messages, Screenshots = images, RawUnchanged = true, BandMeanSquares = vm.SignalBandRows.Select(r => r.MeanSquare) }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Region spectrum UI passed: " + output);
        }
        finally { vm.NewProject(); window.Close(); vm.DisposeSignals(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
        async Task Save(Window target, string name) { var file = Path.Combine(output, name + ".png"); await RenderVersionWindow(target, file, (int)target.Width, (int)target.Height); images.Add(file); }
        static async Task<string> Hash(string path) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(path)));
        static async Task Idle(Window target) { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); target.UpdateLayout(); }
        static bool Inside(FrameworkElement element, Window target) { var b = element.TransformToAncestor(target).TransformBounds(new Rect(element.RenderSize)); return element.IsVisible && b.Left >= 0 && b.Top >= 0 && b.Right <= target.ActualWidth && b.Bottom <= target.ActualHeight; }
    }
}
