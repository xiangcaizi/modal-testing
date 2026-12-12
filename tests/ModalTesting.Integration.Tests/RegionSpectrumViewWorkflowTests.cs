using System.IO;
using System.Security.Cryptography;
using ModalTesting.Desktop.ViewModels;
using OxyPlot;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task RegionSpectrumResetAndSnapshotRemainReadOnlyWhileBusy() => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        ModalTesting.Desktop.Views.SignalComparisonWindow? window = null;
        try
        {
            await vm.OpenSignalAsync(await RegionRecording(files)); AddRegion(vm, "A", 0, 2); AddRegion(vm, "B", 2, 4); await vm.ComputeSignalRegionsAsync();
            var cached = vm.SignalRegions.Select(r => r.Result).ToArray(); var band = vm.SignalBandComparison;
            var plot = vm.SignalComparisonPlot!; plot.Axes[0].Zoom(100, 200); plot.Axes[1].Zoom(.1, .8);
            typeof(MainWindowViewModel).GetProperty(nameof(vm.IsBusy))!.SetValue(vm, true);
            Assert.True(vm.CanExpandSignalComparison);
            window = new(vm); var root = (System.Windows.Controls.DockPanel)window.Content;
            var snapshot = root.Children.OfType<OxyPlot.Wpf.PlotView>().Single().Model;
            var reset = root.Children.OfType<System.Windows.Controls.WrapPanel>().Single().Children.OfType<System.Windows.Controls.Button>().Single(b => b.Name == "ResetComparisonZoom");
            reset.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            new OxyPlot.Wpf.PngExporter { Width = 760, Height = 420 }.ExportToBitmap(snapshot);
            Assert.True(snapshot.Axes[0].ActualMinimum <= 0); Assert.Equal(100, plot.Axes[0].ActualMinimum);
            vm.ResetSignalComparisonZoom(); new OxyPlot.Wpf.PngExporter { Width = 760, Height = 420 }.ExportToBitmap(plot);
            Assert.True(plot.Axes[0].ActualMinimum <= 0); Assert.True(plot.Axes[1].ActualMinimum < .1);
            Assert.Equal(cached, vm.SignalRegions.Select(r => r.Result)); Assert.Same(band, vm.SignalBandComparison);
            typeof(MainWindowViewModel).GetProperty(nameof(vm.IsBusy))!.SetValue(vm, false);
            vm.SelectedSignalRegion = vm.SignalRegions[0]; vm.RemoveSignalRegion(); Assert.False(vm.CanExpandSignalComparison);
            Assert.Equal(2, snapshot.Series.Count);
        }
        finally { window?.Close(); typeof(MainWindowViewModel).GetProperty(nameof(vm.IsBusy))!.SetValue(vm, false); vm.DisposeSignals(); }
    });

    [Theory] [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public Task RegionSpectrumKeepsFrequencyWhenChangingQuantity(int kind) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            var raw = await RegionRecording(files); var hash = SHA256.HashData(await File.ReadAllBytesAsync(raw));
            await vm.OpenSignalAsync(raw); AddRegion(vm, "A", 0, 2); AddRegion(vm, "B", 2, 4); await vm.ComputeSignalRegionsAsync();
            vm.SignalComparisonCurve = vm.SignalCurves[kind];
            var cached = vm.SignalRegions.Select(r => r.Result).ToArray();
            vm.SignalBandMinimum = "100"; vm.SignalBandMaximum = "200";
            await vm.SaveSignalRegionsAsync(files.Path("before.csv"), true);
            var old = vm.SignalComparisonPlot!; old.Axes[0].Zoom(110, 350); old.Axes[1].Zoom(12, 13);
            vm.SignalComparisonCurve = vm.SignalCurves[(kind + 1) % 3];
            var plot = vm.SignalComparisonPlot!;
            Assert.Equal(110, plot.Axes[0].ActualMinimum); Assert.Equal(350, plot.Axes[0].ActualMaximum);
            new OxyPlot.Wpf.PngExporter { Width = 760, Height = 420 }.ExportToBitmap(plot);
            Assert.True(plot.Axes[1].ActualMinimum < 1);
            old.Axes[0].Zoom(500, 600); Assert.Equal(110, plot.Axes[0].ActualMinimum);
            Assert.Equal(cached, vm.SignalRegions.Select(r => r.Result));
            Assert.Equal(.5, vm.SignalBandRows[0].MeanSquare, 9); Assert.Equal(2, vm.SignalBandRows[1].MeanSquare, 9);
            await vm.SaveSignalRegionsAsync(files.Path("after.csv"), true);
            Assert.Equal(await File.ReadAllBytesAsync(files.Path("before.csv")), await File.ReadAllBytesAsync(files.Path("after.csv")));
            var set = files.Path("regions.mtsignalset"); await vm.SaveSignalRegionsAsync(set);
            await vm.OpenSignalRegionsAsync(set); Assert.Null(vm.SignalComparisonPlot);
            await vm.ComputeSignalRegionsAsync(); new OxyPlot.Wpf.PngExporter { Width = 760, Height = 420 }.ExportToBitmap(vm.SignalComparisonPlot!);
            Assert.True(vm.SignalComparisonPlot!.Axes[0].ActualMinimum <= 0);
            await vm.SaveSignalRegionsAsync(files.Path("reopened.csv"), true);
            Assert.Equal(await File.ReadAllBytesAsync(files.Path("before.csv")), await File.ReadAllBytesAsync(files.Path("reopened.csv")));
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(raw))); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { vm.DisposeSignals(); }
    });

    [Theory] [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public Task RegionSpectrumExpandedSnapshotKeepsBothAxesAndRealReadings(int kind) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            await vm.OpenSignalAsync(await RegionRecording(files)); AddRegion(vm, "A", 0, 2); AddRegion(vm, "B", 2, 4); await vm.ComputeSignalRegionsAsync();
            vm.SignalComparisonCurve = vm.SignalCurves[kind];
            var source = vm.SignalComparisonPlot!; source.Axes[0].Zoom(110, 140); source.Axes[1].Zoom(.1, .8);
            var copy = vm.CreateSignalComparisonDetailPlot();
            Assert.Equal(110, copy.Axes[0].ActualMinimum); Assert.Equal(140, copy.Axes[0].ActualMaximum);
            Assert.Equal(.1, copy.Axes[1].ActualMinimum); Assert.Equal(.8, copy.Axes[1].ActualMaximum);
            for (var i = 0; i < 2; i++)
            {
                var line = (LineSeries)copy.Series[i]; var original = (LineSeries)source.Series[i];
                Assert.Equal(original.Points, line.Points); Assert.Equal(original.TrackerFormatString, line.TrackerFormatString);
                Assert.Contains("{0}", line.TrackerFormatString); Assert.Contains("Hz", line.TrackerFormatString);
                Assert.Contains(kind == 0 ? "FFT 幅值" : kind == 1 ? "功率谱" : "功率谱密度", line.TrackerFormatString);
                new OxyPlot.Wpf.PngExporter { Width = 760, Height = 420 }.ExportToBitmap(copy);
                var hit = (line.GetNearestPoint(line.Transform(127.5, line.Points[128].Y), true) ?? line.GetNearestPoint(line.Transform(127.5, line.Points[128].Y), false))!;
                Assert.Contains(line.Points, p => p.Equals(hit.DataPoint));
            }
            source.Axes[0].Zoom(300, 400); Assert.Equal(110, copy.Axes[0].ActualMinimum);
        }
        finally { vm.DisposeSignals(); }
    });

    [Theory] [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public Task RegionSpectrumDeepZoomPaintsActualCurve(int kind) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            await vm.OpenSignalAsync(await RegionRecording(files)); AddRegion(vm, "A", 0, 2); AddRegion(vm, "B", 2, 4); await vm.ComputeSignalRegionsAsync();
            vm.SignalComparisonCurve = vm.SignalCurves[kind];
            foreach (var plot in new[] { vm.SignalComparisonPlot!, vm.CreateSignalComparisonDetailPlot() })
            {
                var line = (LineSeries)plot.Series[0]; var points = line.Points.ToArray();
                var center = .5 * (points[128].Y + points[129].Y); var half = Math.Abs(points[128].Y - points[129].Y) * 1e-8;
                plot.Axes[0].Zoom(127, 130); plot.Axes[1].Zoom(center - half, center + half);
                AssertRegionPainted(plot, line.Color); Assert.Equal(points, line.Points);
            }
        }
        finally { vm.DisposeSignals(); }
    });
    private static void AssertRegionPainted(PlotModel plot, OxyColor color)
    {
        var bitmap = new OxyPlot.Wpf.PngExporter { Width = 760, Height = 420 }.ExportToBitmap(plot);
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4]; bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        var count = 0;
        for (var y = (int)plot.PlotArea.Top + 3; y < (int)plot.PlotArea.Bottom - 3; y++)
        for (var x = (int)plot.PlotArea.Left + 3; x < (int)plot.PlotArea.Right - 3; x++)
        {
            var p = (y * bitmap.PixelWidth + x) * 4;
            // The 1.5-pixel curve is antialiased; exclude gray annotations and the other orange curve.
            if (Math.Abs(pixels[p] - color.B) < 55 && Math.Abs(pixels[p + 1] - color.G) < 55 && Math.Abs(pixels[p + 2] - color.R) < 55) count++;
        }
        Assert.True(count > 20, $"Region curve missing under zoom: {count} pixels");
    }
}
