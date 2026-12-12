using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory] [InlineData(false, false)] [InlineData(false, true)] [InlineData(true, false)] [InlineData(true, true)]
    public Task DeepZoomStillPaintsH1AndCoherence(bool impact, bool coherence) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            var path = files.Path("viewport.mtproj"); await new ProjectStore().SaveFileAsync(path, H1ReadoutFixture.Project(impact));
            Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            var editor = vm.CreateSavedTransferEditor(); editor.Curve = 1;
            var plot = coherence ? editor.CoherencePlot! : editor.H1Plot!;
            var series = (LineSeries)plot.Series[0]; var original = series.Points.ToArray();
            var center = series.Points[90].Y; var half = coherence ? .00002 : .02;
            plot.Axes[0].Zoom(80, 100); plot.Axes[1].Zoom(center - half, center + half);
            AssertPainted(plot, series.Color);
            Assert.Equal(original, series.Points); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { vm.DisposeSignals(); }
    });

    [Theory] [InlineData(0)] [InlineData(1)]
    public Task SingleAndCommonResultPaintVisibleSegmentUnderDeepZoom(int pathKind) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            var path = files.Path("modal.mtproj"); await new ProjectStore().SaveFileAsync(path, ModalPlotFixture.Create(pathKind));
            Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            using ModalComparisonModel viewer = pathKind == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm);
            viewer.Presentation = "相位";
            var plot = viewer.Cards[0].Primary; var series = (LineSeries)plot.Series[0]; var original = series.Points.ToArray();
            var center = series.Points[100];
            plot.Axes[0].Zoom(series.Points[90].X, series.Points[110].X); plot.Axes[1].Zoom(center.Y - .00001, center.Y + .00001);
            AssertPainted(plot, series.Color);
            Assert.Equal(original, series.Points); Assert.False(vm.IsDirty); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { vm.DisposeSignals(); }
    });

    private static void AssertPainted(PlotModel plot, OxyColor color)
    {
        var bitmap = new OxyPlot.Wpf.PngExporter { Width = 760, Height = 420 }.ExportToBitmap(plot);
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4]; bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        var count = 0;
        for (var y = (int)plot.PlotArea.Top + 3; y < (int)plot.PlotArea.Bottom - 3; y++)
        for (var x = (int)plot.PlotArea.Left + 3; x < (int)plot.PlotArea.Right - 3; x++)
        {
            var p = (y * bitmap.PixelWidth + x) * 4;
            if (Math.Abs(pixels[p] - color.B) < 12 && Math.Abs(pixels[p + 1] - color.G) < 12 && Math.Abs(pixels[p + 2] - color.R) < 12) count++;
        }
        Assert.True(count > 20, $"Visible data must be painted inside the viewport; found {count} curve pixels.");
    }

    [Theory]
    [InlineData(-1000000, 5, 1000000, 5, 0, 5, 10, 5)]
    [InlineData(5, 1000000, 5, -1000000, 5, 10, 5, 0)]
    [InlineData(-1000000, -1000000, 1000000, 1000000, 0, 0, 10, 10)]
    public void ViewportClippingPreservesSegmentIntersections(double x1, double y1, double x2, double y2, double ax, double ay, double bx, double by)
    {
        Assert.True(ViewportLineSeries.ClipSegment(new(0, 0, 10, 10), new(x1, y1), new(x2, y2), out var a, out var b));
        Assert.Equal(ax, a.X, 7); Assert.Equal(ay, a.Y, 7); Assert.Equal(bx, b.X, 7); Assert.Equal(by, b.Y, 7);
    }

    [Fact]
    public void ViewportClippingRejectsExteriorAndUndefinedSegments()
    {
        var box = new OxyRect(0, 0, 10, 10);
        Assert.False(ViewportLineSeries.ClipSegment(box, new(-10, 5), new(-1, 6), out _, out _));
        Assert.False(ViewportLineSeries.ClipSegment(box, new(5, double.NaN), new(6, 6), out _, out _));
        Assert.True(ViewportLineSeries.ClipSegment(box, new(2, 3), new(4, 5), out var a, out var b));
        Assert.Equal(new ScreenPoint(2, 3), a); Assert.Equal(new ScreenPoint(4, 5), b);
    }
}
