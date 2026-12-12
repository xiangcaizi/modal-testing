using System.IO;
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
    [Theory] [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    public Task StabilityChainReadsStoredCandidatesAndPreservesResults(int method) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            var path = files.Path("scan.mtproj");
            await new ProjectStore().SaveFileAsync(path, StabilityReadoutFixture.Create(method));
            Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            var before = await StabilityExport(vm, method, files.Path("before.csv"));
            FocusStabilityChain(vm, method);
            var plot = StabilityPlot(vm, method); var result = StabilityResult(vm, method);
            _ = new SvgExporter { Width = 900, Height = 480 }.ExportToString(plot);
            var chain = Assert.Single(plot.Series.OfType<LineSeries>(), s => Equals(s.Tag, "candidate-chain"));
            Assert.True(chain.Points.Count > 1);
            var known = method == 4 ? vm.PolyGroups.Select(g => new DataPoint(g.FrequencyHz, g.Degree))
                : method == 3 ? vm.Polyreference!.Scan.Poles.Select(p => new DataPoint(p.FrequencyHz, p.Degree))
                : (method == 2 ? vm.AdvancedSharedModal!.Scan : vm.AdvancedModal!).Poles.Select(p => new DataPoint(p.FrequencyHz, p.Order));
            Assert.All(chain.Points, p => Assert.Contains(p, known));
            for (var i = 1; i < chain.Points.Count; i++)
            {
                var a = chain.Transform(chain.Points[i - 1]); var b = chain.Transform(chain.Points[i]);
                var hit = chain.GetNearestPoint(new ScreenPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2), true)
                    ?? chain.GetNearestPoint(new ScreenPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2), false);
                Assert.NotNull(hit); Assert.Contains(hit.DataPoint, chain.Points);
                Assert.Equal(Math.Truncate(hit.DataPoint.Y), hit.DataPoint.Y);
                Assert.Contains(method == 4 ? "组中心频率" : "频率:", hit.Text);
                Assert.Contains(method >= 3 ? "多项式次数:" : "模型阶次:", hit.Text); Assert.Contains("Hz", hit.Text);
            }
            Assert.False(vm.IsDirty); Assert.Same(result, StabilityResult(vm, method));
            Assert.True(await vm.SaveProjectAsync(path), vm.ErrorMessage);
            Assert.Equal(before, await StabilityExport(vm, method, files.Path("after.csv")));
            Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage); FocusStabilityChain(vm, method);
            Assert.Equal(before, await StabilityExport(vm, method, files.Path("reopened.csv")));
            Assert.Equal(0, hardware.OpenCalls);
        }
        finally { vm.DisposeSignals(); }
    });

    [Theory] [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    public Task StabilityMarkersNameActualFrequencyAndOrder(int method) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            var path = files.Path("scan.mtproj"); await new ProjectStore().SaveFileAsync(path, StabilityReadoutFixture.Create(method));
            Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage); FocusStabilityChain(vm, method);
            var plot = StabilityPlot(vm, method); _ = new SvgExporter { Width = 900, Height = 480 }.ExportToString(plot);
            foreach (var series in plot.Series.OfType<ScatterSeries>().Where(s => s.Points.Count > 0))
            {
                var p = series.Points[0]; var hit = series.GetNearestPoint(series.Transform(p.X, p.Y), false);
                Assert.NotNull(hit); Assert.Equal(new DataPoint(p.X, p.Y), hit.DataPoint);
                Assert.Contains("频率:", hit.Text); Assert.Contains("Hz", hit.Text);
                Assert.Contains(method >= 3 ? "多项式次数:" : "模型阶次:", hit.Text);
                Assert.Contains(series.Title, hit.Text); Assert.DoesNotContain("NaN", hit.Text);
            }
            // Deep zoom may reveal nearby poles, but must not change a candidate's value or identity.
            var axis = plot.Axes[0]; axis.Zoom(100.12345678, 100.12345679);
            _ = new SvgExporter { Width = 900, Height = 480 }.ExportToString(plot);
            axis.GetTickValues(out var labels, out _, out _);
            var visible = labels.Where(v => v >= axis.ActualMinimum && v <= axis.ActualMaximum).ToArray();
            Assert.True(visible.Length > 1); Assert.Equal(visible.Length, visible.Select(axis.FormatValue).Distinct().Count());
            plot.ResetAllAxes(); Assert.False(vm.IsDirty);
        }
        finally { vm.DisposeSignals(); }
    });

    private static PlotModel StabilityPlot(MainWindowViewModel vm, int method) =>
        (method >= 3 ? vm.PolyStabilityPlot : method == 2 ? vm.SharedAdvancedStabilityPlot : vm.AdvancedStabilityPlot)!;
    private static object StabilityResult(MainWindowViewModel vm, int method) =>
        method >= 3 ? vm.Polyreference! : method == 2 ? vm.AdvancedSharedModal! : vm.AdvancedModal!;
    private static void FocusStabilityChain(MainWindowViewModel vm, int method)
    {
        if (method >= 3)
            vm.PolyCandidate = method == 4 ? vm.PolyCandidates.Last(r => r.Group?.PreviousKey is not null)
                : vm.PolyCandidates.Last(r => !r.Pole.RepeatedCluster && r.Pole.PreviousIndex is not null);
        else vm.SelectPole((method == 2 ? vm.SharedAdvancedRows : vm.AdvancedRows).Last(r => r.Pole.PreviousIndex is not null).Pole.Key, method == 2);
    }
    private static async Task<string> StabilityExport(MainWindowViewModel vm, int method, string path)
    {
        if (method < 2) Assert.True(await vm.ExportCurrentModalParametersAsync(path), vm.ErrorMessage);
        else { Assert.True(vm.PrepareCommonExport()); Assert.True(await vm.ExportResultsAsync(path), vm.ErrorMessage); }
        var result = await File.ReadAllTextAsync(path);
        var source = method >= 3 ? ExportSource.PolyreferenceModes : method == 2 ? ExportSource.AdvancedSharedModes : ExportSource.AdvancedModes;
        await new ResultExportWriter().WriteFileAsync(path + ".scan.csv", ResultExport.Prepare(vm.CaptureProject(), new(source, ExportContent.Stability, ExportFormat.Csv)));
        return result + await File.ReadAllTextAsync(path + ".scan.csv");
    }
}
