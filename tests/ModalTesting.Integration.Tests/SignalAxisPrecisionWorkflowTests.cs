using System.IO;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using ModalTesting.Numerics.Signals;
using OxyPlot;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData(false, 0)] [InlineData(false, 1)] [InlineData(false, 2)] [InlineData(false, 3)]
    [InlineData(true, 0)] [InlineData(true, 1)] [InlineData(true, 2)] [InlineData(true, 3)]
    public Task TransferAxisLabelsDistinguishNarrowViewsWithoutChangingResults(bool impact, int curve) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            var path = files.Path("axis.mtproj");
            await new ProjectStore().SaveFileAsync(path, H1ReadoutFixture.Project(impact));
            Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            var fingerprint = vm.CurrentSignalTransfer!.Spectrum.Fingerprint;
            async Task<string> Export(string name)
            {
                var file = files.Path(name);
                await new ResultExportWriter().WriteFileAsync(file, ResultExport.Prepare(vm.CaptureProject(),
                    new(ExportSource.SignalH1, ExportContent.Curve, ExportFormat.Csv)));
                return await File.ReadAllTextAsync(file);
            }
            var before = await Export("before.csv");
            var editor = vm.CreateSavedTransferEditor(); editor.Curve = curve;
            CheckSignalAxisTicks(editor.H1Plot!, 1, curve == 1 ? 179 : .001, curve == 1 ? 179.00001 : .001000001);
            CheckSignalAxisTicks(editor.CoherencePlot!, 1, .9999, .9999001);
            CheckSignalAxisTicks(editor.H1Plot!, 0, 100, 100.00001);
            CheckSignalAxisTicks(editor.ForceSpectrumPlot!, 0, 100, 100.00001);
            CheckSignalAxisTicks(editor.ResponseSpectrumPlot!, 0, 100, 100.00001);
            editor.ResetFrequencyZoom();
            Assert.Equal(fingerprint, editor.SelectedResult!.Fingerprint);
            Assert.True(await vm.SaveProjectAsync(path), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            Assert.Equal(before, await Export("after.csv"));
            Assert.Equal(0, hardware.OpenCalls);
        }
        finally { vm.DisposeSignals(); }
    });

    [Theory] [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public Task SignalAxisLabelsDistinguishNarrowViewsWithoutChangingSamples(int curve) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            var raw = await files.Record(); var original = await File.ReadAllBytesAsync(raw);
            Assert.True(await vm.OpenSignalAsync(raw), vm.ErrorMessage);
            foreach (var axis in vm.SignalTimePlot!.Axes.Where(a => a.Position != OxyPlot.Axes.AxisPosition.Bottom))
                CheckSignalAxisTicks(vm.SignalTimePlot, vm.SignalTimePlot.Axes.IndexOf(axis), -.001000001, -.001);
            await vm.AnalyzeSignalAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
            var result = vm.SignalResult;
            vm.SignalCurve = vm.SignalCurves[curve];
            await vm.SaveSignalOutputAsync(files.Path("before.csv"), "spectrum");
            CheckSignalAxisTicks(vm.SignalSpectrumPlot!, 1, .123456, .12345601);
            CheckSignalAxisTicks(vm.SignalTimePlot!, 1, -.12345601, -.123456);
            CheckSignalAxisTicks(vm.SignalTimePlot!, 0, .123456, .124456);
            Assert.Same(result, vm.SignalResult);
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            await vm.SaveSignalOutputAsync(files.Path("after.csv"), "spectrum");
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            Assert.Equal(original, await File.ReadAllBytesAsync(raw)); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { vm.DisposeSignals(); }
    });

    [Theory] [InlineData(0)] [InlineData(1)]
    public Task ImpactPreviewAxisLabelsPreserveBothPhysicalQuantities(int response) => OnDispatcher(async () =>
    {
        var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            var reader = new SignalImpactFixture.Reader(count: 12000, triggers: [512]);
            var options = SignalImpactFixture.Options(reader);
            var review = await new SignalImpactAnalyzer().DetectAsync(reader, options, [response], new(10, 64));
            var editor = new SignalTransferEditorModel(vm, reader.Header, options); editor.RestoreImpacts(review);
            var channels = new[] { 2, response };
            editor.PublishImpactWaveform(await SignalImpactAnalyzer.ReadAsync(reader, channels, 448, options.SegmentLength, default), channels);
            var plot = editor.ImpactPlot!;
            var samples = plot.Series.OfType<OxyPlot.Series.LineSeries>().Select(s => s.Points.ToArray()).ToArray();
            CheckSignalAxisTicks(plot, 1, 20, 20.000001);
            CheckSignalAxisTicks(plot, 2, -.12345601, -.123456);
            editor.ResetImpactZoom();
            Assert.Contains("N", plot.Axes[1].Title); Assert.Contains("m/s²", plot.Axes[2].Title);
            for (var i = 0; i < samples.Length; i++) Assert.Equal(samples[i], ((OxyPlot.Series.LineSeries)plot.Series[i]).Points);
            Assert.Equal(0, hardware.OpenCalls);
        }
        finally { vm.DisposeSignals(); }
    });

    private static void CheckSignalAxisTicks(PlotModel plot, int index, double low, double high)
    {
        plot.Axes[index].Zoom(low, high);
        _ = new SvgExporter { Width = 900, Height = 480 }.ExportToString(plot);
        var axis = plot.Axes[index]; axis.GetTickValues(out var values, out _, out _);
        var ticks = values.Where(v => v >= axis.ActualMinimum && v <= axis.ActualMaximum).ToArray();
        Assert.True(ticks.Length >= 2, "Expected multiple ticks in the zoomed interval");
        Assert.Equal(ticks.Length, ticks.Select(axis.FormatValue).Distinct().Count());
        Assert.Equal(low, axis.ActualMinimum); Assert.Equal(high, axis.ActualMaximum);
    }
}
