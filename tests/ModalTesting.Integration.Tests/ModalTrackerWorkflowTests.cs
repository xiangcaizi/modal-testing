using System.Globalization;
using System.IO;
using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed class ModalTrackerWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-tracker-").FullName;
    private string FilePath(string name) => Path.Combine(directory, name);

    [Fact]
    public void PhaseWrapTrackerMustNotInventAMidpointReading()
    {
        var definition = RealModalFixture.Project(RealModalFixture.Create(true)).Measurements[0].Definition;
        var samples = new[] { new FrfSample(27, Complex.FromPolarCoordinates(1, 179 * Math.PI / 180)),
            new FrfSample(28, Complex.FromPolarCoordinates(1, -179 * Math.PI / 180)) };
        var plot = ModalResultPlots.Create(new("wrap", 27, 28, "原重构", []),
            new(definition, "P1", "F1", samples, samples, 0), "相位", null);
        Render(plot);
        var line = (LineSeries)plot.Series[0];
        var hit = Track(line, line.Transform(new DataPoint(27.5, 0)));
        Assert.Contains(hit.DataPoint, line.Points);
        Assert.InRange(Math.Abs(hit.DataPoint.Y), 178.99, 179.01);
        Assert.Contains("相位:", hit.Text); Assert.Contains("°", hit.Text);
    }

    [Theory][InlineData(0, 0)][InlineData(0, 1)][InlineData(0, 2)]
    [InlineData(1, 0)][InlineData(1, 1)][InlineData(2, 0)][InlineData(2, 2)]
    public async Task CurrentMainLinkedAndSavedPlotsTrackStoredPointsWithoutChangingExports(int path, int kind)
    {
        await new ProjectStore().SaveFileAsync(FilePath("input.mtproj"), ModalPlotFixture.Create(path));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(FilePath("input.mtproj")), vm.ErrorMessage);
        if (path == 0 && kind == 1) await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        else if (path == 0 && kind == 2) await vm.FitRealModalAsync();
        else if (path == 1 && kind == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
        else if (path == 2 && kind == 2) await vm.FitMatrixDynamicsAsync();
        Assert.False(vm.HasError, vm.ErrorMessage);
        using ModalComparisonModel viewer = path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm);
        viewer.CompareOriginal = true;
        if (path == 0) { Assert.True(vm.PrepareCurrentDynamicsExport()); vm.SelectedExportContentKind = ExportContent.DynamicsComparison; }
        else { Assert.True(vm.PrepareCommonExport()); vm.SelectedExportContentKind = ExportContent.CommonCurves; }
        Assert.True(await vm.ExportResultsAsync(FilePath("before.csv")), vm.ErrorMessage);
        var result = path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent;
        foreach (var form in viewer.Presentations)
        {
            viewer.Presentation = form;
            foreach (var card in viewer.Cards)
            {
                Check(card.Primary, form == "幅值 + 相位" ? "幅值" : form);
                if (card.Phase is not null) Check(card.Phase, "相位");
            }
        }
        foreach (var curve in vm.Curves)
        {
            if (path == 0)
            {
                vm.AnalysisCurve = curve;
                Check(vm.AnalysisResultPlot!, curve.Label); Check(vm.AnalysisResidualPlot!, "残差幅值");
                if (vm.RealModalPlot is { } real) Check(real, curve.Label);
            }
            else
            {
                vm.CommonCurve = curve.Label;
                foreach (var channel in vm.CommonChannels)
                {
                    vm.CommonChannelId = channel.Definition.Id;
                    Check(vm.CommonFitPlot!, curve.Label); Check(vm.CommonResidualPlot!, "残差幅值");
                }
                if (path == 1)
                {
                    vm.SharedCurve = curve.Label; Check(vm.SharedAdvancedFitPlot!, curve.Label); Check(vm.SharedAdvancedResidualPlot!, "残差幅值");
                }
                else
                {
                    vm.PolyCurve = curve.Label; Check(vm.PolyFitPlot!, curve.Label); Check(vm.PolyResidualPlot!, "残差幅值");
                    if (vm.MatrixDynamicsPlot is { } matrix) Check(matrix, curve.Label);
                }
            }
        }
        Assert.Same(result, path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent);
        Assert.True(await vm.ExportResultsAsync(FilePath("after.csv")), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(FilePath("before.csv")), await File.ReadAllTextAsync(FilePath("after.csv")));
        Assert.True(await vm.SaveProjectAsync(FilePath("saved.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(FilePath("saved.mtproj")), vm.ErrorMessage);
        Check(viewer.Cards[0].Primary, viewer.Presentation);
        if (path == 0)
        {
            vm.AnalysisVersionName = "游标检查"; Assert.True(vm.SaveSingleAnalysisVersion(), vm.ErrorMessage); vm.VersionB = vm.VersionA;
            foreach (var curve in new[] { "幅值", "相位", "实部", "虚部" })
            {
                vm.VersionCurve = curve; Check(vm.VersionReconstructionPlot!, curve); Check(vm.VersionResidualPlot!, "残差幅值");
                Check(vm.CreateVersionPlotSnapshot(), curve);
            }
        }
        vm.DisposeSignals();
    }

    private static void Render(PlotModel plot) => _ = new SvgExporter { Width = 800, Height = 500 }.ExportToString(plot);
    private static TrackerHitResult Track(LineSeries line, ScreenPoint point) => line.GetNearestPoint(point, true) ?? line.GetNearestPoint(point, false);
    private static void Check(PlotModel plot, string form)
    {
        Render(plot);
        foreach (var line in plot.Series.Cast<LineSeries>())
        {
            Assert.False(line.CanTrackerInterpolatePoints);
            var pair = line.Points.Zip(line.Points.Skip(1)).FirstOrDefault(p => double.IsFinite(p.First.Y) && double.IsFinite(p.Second.Y));
            if (pair.Equals(default((DataPoint, DataPoint)))) continue; // An all-zero complex model has no defined phase.
            var hit = Track(line, line.Transform(new DataPoint((pair.First.X + pair.Second.X) / 2, (pair.First.Y + pair.Second.Y) / 2)));
            Assert.Contains(hit.DataPoint, line.Points);
            Assert.Contains("频率: " + hit.DataPoint.X.ToString("G12", CultureInfo.InvariantCulture) + " Hz", hit.Text);
            Assert.Contains(form + ": " + hit.DataPoint.Y.ToString("G12", CultureInfo.InvariantCulture) + (form == "相位" ? " °" : " m/N"), hit.Text);
        }
    }
    public void Dispose() => Directory.Delete(directory, true);
}
