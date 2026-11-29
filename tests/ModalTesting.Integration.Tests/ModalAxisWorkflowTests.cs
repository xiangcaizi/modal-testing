using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed class ModalAxisWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-axis-").FullName;
    private string FilePath(string name) => Path.Combine(directory, name);

    [Theory][InlineData(.001, .00000001)][InlineData(-.001, .00000001)][InlineData(.000000001, .00000000000001)]
    public void NarrowOrdinateTicksRemainDistinct(double low, double width)
    {
        var definition = ModalPlotFixture.Create(0).Measurements[0].Definition;
        var samples = new[] { new FrfSample(20, new(low, 0)), new FrfSample(21, new(low + width, 0)) };
        var plot = ModalResultPlots.Create(new("axis", 20, 21, "原重构", []),
            new(definition, "P1", "F1", samples, samples, 0), "实部", null);
        Check(plot, low, low + width);
    }

    [Theory][InlineData(0, 0)][InlineData(0, 1)][InlineData(0, 2)]
    [InlineData(1, 0)][InlineData(1, 1)][InlineData(2, 0)][InlineData(2, 2)]
    public async Task ModalAxesStayReadableAcrossCurrentRefinedAndSavedViews(int path, int kind)
    {
        await new ProjectStore().SaveFileAsync(FilePath("input.mtproj"), ModalPlotFixture.Create(path));
        var vm = new MainWindowViewModel();
        try
        {
            Assert.True(await vm.OpenProjectAsync(FilePath("input.mtproj")), vm.ErrorMessage);
            if (path == 0 && kind == 1) await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 0 && kind == 2) await vm.FitRealModalAsync();
            else if (path == 1 && kind == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 2 && kind == 2) await vm.FitMatrixDynamicsAsync();
            Assert.False(vm.HasError, vm.ErrorMessage);
            using ModalComparisonModel viewer = path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm);
            Assert.True(path == 0 ? vm.PrepareCurrentDynamicsExport() : vm.PrepareCommonExport());
            vm.SelectedExportContentKind = path == 0 ? ExportContent.DynamicsComparison : ExportContent.CommonCurves;
            Assert.True(await vm.SaveProjectAsync(FilePath("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.ExportResultsAsync(FilePath("before.csv")), vm.ErrorMessage);
            var result = path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent;
            foreach (var card in viewer.Cards) Check(card.Phase!, 45, 65);
            foreach (var form in viewer.Presentations)
            {
                viewer.Presentation = form;
                foreach (var card in viewer.Cards) Check(card.Primary, .001, .00100001);
            }
            Assert.False(vm.IsDirty);
            Assert.Same(result, path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent);
            viewer.SelectedResultKey = "Original";
            viewer.SelectedResultKey = ((SingleModalResultKind)kind).ToString();
            foreach (var curve in vm.Curves)
            {
                if (path == 0)
                {
                    vm.AnalysisCurve = curve; Check(vm.AnalysisResultPlot!, .001, .00100001);
                    Check(vm.AnalysisResidualPlot!, .001, .00100001);
                    if (vm.RealModalPlot is { } real) Check(real, .001, .00100001);
                }
                else
                {
                    vm.CommonCurve = curve.Label;
                    Check(vm.CommonFitPlot!, .001, .00100001); Check(vm.CommonResidualPlot!, .001, .00100001);
                }
            }
            Assert.True(await vm.ExportResultsAsync(FilePath("after.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(FilePath("before.csv")), await File.ReadAllTextAsync(FilePath("after.csv")));
            Assert.True(await vm.OpenProjectAsync(FilePath("saved.mtproj")), vm.ErrorMessage);
            viewer.Presentation = "幅值 + 相位"; Check(viewer.Cards[0].Phase!, 45, 65);
            if (kind > 0)
            {
                if (path != 0) vm.ClearCommonRefinementCommand.Execute(null);
                else if (kind == 1) vm.ClearSingleRefinementCommand.Execute(null);
                else vm.ClearRealModalCommand.Execute(null);
                Check(viewer.Cards[0].Phase!, 45, 65);
            }
            viewer.ResetCommand.Execute(null);
            Check(viewer.Cards[0].Phase!, -180, 180);
            if (path == 0)
            {
                Assert.True(vm.SaveSingleAnalysisVersion(), vm.ErrorMessage); vm.VersionB = vm.VersionA; vm.VersionCurve = "相位";
                Check(vm.VersionReconstructionPlot!, .001, .00100001);
                Check(vm.CreateVersionPlotSnapshot(), .001, .00100001);
            }
            vm.NewProject(); Assert.Empty(viewer.Cards);
        }
        finally { vm.DisposeSignals(); }
    }

    private static void Check(PlotModel plot, double low, double high)
    {
        var points = plot.Series.OfType<LineSeries>().Select(s => s.Points.ToArray()).ToArray();
        plot.Axes[0].Zoom(20.12345678, 20.12345679);
        plot.Axes[1].Zoom(low, high);
        _ = new SvgExporter { Width = 800, Height = 280 }.ExportToString(plot);
        var axis = plot.Axes[1]; axis.GetTickValues(out var labels, out _, out _);
        var visible = labels.Where(v => v >= axis.ActualMinimum && v <= axis.ActualMaximum).ToArray();
        Assert.True(visible.Length >= 2, $"Only {visible.Length} visible ticks in {low:R}—{high:R}");
        var text = visible.Select(axis.FormatValue).ToArray();
        Assert.Equal(text.Length, text.Distinct().Count());
        var frequency = plot.Axes[0]; frequency.GetTickValues(out var frequencyLabels, out _, out _);
        var visibleFrequency = frequencyLabels.Where(v => v >= frequency.ActualMinimum && v <= frequency.ActualMaximum).ToArray();
        Assert.True(visibleFrequency.Length >= 2);
        Assert.Equal(visibleFrequency.Length, visibleFrequency.Select(frequency.FormatValue).Distinct().Count());
        Assert.Equal(low, axis.ActualMinimum); Assert.Equal(high, axis.ActualMaximum);
        var lines = plot.Series.OfType<LineSeries>().ToArray();
        for (var i = 0; i < lines.Length; i++) Assert.Equal(points[i], lines[i].Points);
    }
    public void Dispose() => Directory.Delete(directory, true);
}
