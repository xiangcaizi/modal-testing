using System.IO;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory] [InlineData(false)] [InlineData(true)]
    public Task ReloadedWaveformRetainsVisibleCurveAndOriginalSamples(bool analyzed) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            var raw = await files.Record(); var bytes = await File.ReadAllBytesAsync(raw);
            Assert.True(await vm.OpenSignalAsync(raw)); if (analyzed) await vm.AnalyzeSignalAsync();
            var result = vm.SignalResult;
            await vm.RefreshSignalViewportAsync(.5, .6, 760);
            var plot = vm.SignalTimePlot!; var series = (LineSeries)plot.Series[0]; var points = series.Points.ToArray();
            var center = points[100].Y;
            plot.Axes[1].Zoom(center - 1e-7, center + 1e-7); AssertPainted(plot, series.Color);
            await vm.RefreshSignalViewportAsync(.5, .6, 760); AssertPainted(plot, series.Color);
            Assert.Equal(points, ((LineSeries)plot.Series[0]).Points); Assert.Same(result, vm.SignalResult);
            Assert.Equal(bytes, await File.ReadAllBytesAsync(raw)); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { vm.DisposeSignals(); }
    });

    [Theory] [InlineData(false, 0)] [InlineData(false, 1)] [InlineData(false, 2)] [InlineData(false, 3)] [InlineData(true, 0)]
    public Task CandidatePlotsAndChainCopiesReadStoredBinsWithUnits(bool shared, int curve) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            var items = NoisySharedFixture.Create(.001); var path = files.Path("candidate.mtproj");
            await new ProjectStore().SaveFileAsync(path, shared ? new(items, items[0].Definition.Id) : new([items[1]], items[1].Definition.Id));
            Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            if (shared) { vm.UseSharedAdvanced = true; vm.SharedReferenceConfirmed = true; vm.SharedHighOrder = "20"; await vm.ScanSharedAdvancedAsync(); }
            else { vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced); vm.AdvancedHighOrder = "20"; await vm.RunAnalysisAsync(); }
            Assert.False(vm.HasError, vm.ErrorMessage);
            string Evidence() => JsonSerializer.Serialize(shared ? (object)vm.AdvancedSharedModal!.Consistency!.Review!.Evidence : vm.AdvancedModal!.CandidateReview!.Evidence);
            var evidence = Evidence();
            async Task<string> Csv(string name)
            {
                var file = files.Path(name);
                await new ResultExportWriter().WriteFileAsync(file, ResultExport.Prepare(vm.CaptureProject(), new(shared ? ExportSource.AdvancedSharedModes : ExportSource.AdvancedModes, ExportContent.Stability, ExportFormat.Csv)));
                return await File.ReadAllTextAsync(file);
            }
            var before = await Csv("before.csv");
            if (shared) vm.SharedCandidate = vm.SharedAdvancedRows.First(r => r.Review?.Channels.Count > 0);
            else { vm.AdvancedCandidate = vm.AdvancedRows.First(r => r.SingleReview is not null); vm.CandidateCurve = vm.Curves.Single(c => (int)c.Kind == curve); }
            var plots = shared ? new[] { vm.SharedCandidateLocalPlot! } : new[] { vm.SingleCandidateLocalPlot!, vm.CandidateDiagnosticPlot!, vm.SingleChainLocalPlot! };
            foreach (var plot in plots)
            {
                Assert.NotNull(plot); _ = new SvgExporter { Width = 900, Height = 500 }.ExportToString(plot);
                foreach (var line in plot.Series.Cast<LineSeries>())
                {
                    var points = line.Points.Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y)).ToArray();
                    if (points.Length < 2) continue;
                    var a = points[points.Length / 2 - 1]; var b = points[points.Length / 2];
                    var target = line.Transform(new DataPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2));
                    var hit = line.GetNearestPoint(target, true) ?? line.GetNearestPoint(target, false);
                    Assert.NotNull(hit); Assert.Contains(hit.DataPoint, line.Points);
                    Assert.Contains("Hz", hit.Text); Assert.Contains(plot.Axes[1].Title.Contains("相位") ? "°" : "m/N", hit.Text);
                    Assert.False(line.CanTrackerInterpolatePoints);
                }
                CheckSignalAxisTicks(plot, 0, 100, 100.00001);
            }
            Assert.Equal(evidence, Evidence()); Assert.Equal(before, await Csv("after.csv"));
            Assert.True(await vm.SaveProjectAsync(path), vm.ErrorMessage); Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            Assert.Equal(evidence, Evidence()); Assert.Equal(before, await Csv("reopened.csv")); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { vm.DisposeSignals(); }
    });

    [Fact]
    public Task InputFrequencyPreviewKeepsCurveVisibleUnderDeepZoom() => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            var path = files.Path("input.mtproj"); await new ProjectStore().SaveFileAsync(path, ModalPlotFixture.Create(0));
            Assert.True(await vm.OpenProjectAsync(path)); vm.AnalysisCurve = vm.Curves.Single(c => c.Kind == CurveKind.Phase);
            var plot = vm.AnalysisInputPlot!; var line = (LineSeries)plot.Series[0]; var point = line.Points[100];
            plot.Axes[0].Zoom(line.Points[90].X, line.Points[110].X); plot.Axes[1].Zoom(point.Y - .00001, point.Y + .00001);
            AssertPainted(plot, line.Color); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { vm.DisposeSignals(); }
    });
}
