using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed class ModalPlotWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-plot-").FullName;
    private string FilePath(string name) => Path.Combine(directory, name);
    private async Task<MainWindowViewModel> Open(int path, int kind)
    {
        await new ProjectStore().SaveFileAsync(FilePath("input.mtproj"), ModalPlotFixture.Create(path));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(FilePath("input.mtproj")), vm.ErrorMessage);
        if (path == 0 && kind == 1) await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        else if (path == 0 && kind == 2) await vm.FitRealModalAsync();
        else if (path == 1 && kind == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
        else if (path == 2 && kind == 2) await vm.FitMatrixDynamicsAsync();
        Assert.False(vm.HasError, vm.ErrorMessage); return vm;
    }

    [Theory][InlineData(0, 0)][InlineData(0, 1)][InlineData(0, 2)]
    [InlineData(1, 0)][InlineData(1, 1)][InlineData(2, 0)][InlineData(2, 2)]
    public async Task PhaseGapsAgreeAcrossMainViewerAndCurveExport(int path, int kind)
    {
        var vm = await Open(path, kind);
        using ModalComparisonModel viewer = path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm);
        viewer.CompareOriginal = true;
        foreach (var form in viewer.Presentations)
        {
            viewer.Presentation = form;
            foreach (var card in viewer.Cards)
            {
                Check(card.Primary, card.Channel, form == "幅值 + 相位" ? "幅值" : form);
                if (card.Phase is not null) Check(card.Phase, card.Channel, "相位");
            }
        }
        if (path == 0)
        {
            vm.AnalysisCurve = vm.Curves.Single(c => c.Kind == CurveKind.Phase);
            Check(vm.AnalysisResultPlot!, viewer.Cards[0].Channel, "相位");
            Assert.True(vm.PrepareCurrentDynamicsExport()); vm.SelectedExportContentKind = ExportContent.DynamicsComparison;
        }
        else
        {
            vm.CommonCurve = "相位";
            foreach (var card in viewer.Cards)
            {
                vm.CommonChannelId = card.Channel.Definition.Id; Check(vm.CommonFitPlot!, card.Channel, "相位");
            }
            Assert.True(vm.PrepareCommonExport()); vm.SelectedExportContentKind = ExportContent.CommonCurves;
        }
        vm.EnglishDynamicsTable = true;
        Assert.True(await vm.ExportResultsAsync(FilePath("curves.csv")), vm.ErrorMessage);
        var csv = ExportCsv.Read(await File.ReadAllTextAsync(FilePath("curves.csv")));
        var inputHeader = path == 0 ? "measured_phase_deg" : "input_phase_deg";
        var fittedHeader = path == 0 ? "model_phase_deg" : "fitted_phase_deg";
        var index = 0;
        foreach (var card in viewer.Cards)
            for (var k = 0; k < card.Channel.Input.Count; k++, index++)
            {
                Assert.Equal(card.Channel.Input[k].Magnitude == 0, csv[index][inputHeader] == "");
                Assert.Equal(card.Channel.Samples[k].Magnitude == 0, csv[index][fittedHeader] == "");
            }
        Assert.True(await vm.SaveProjectAsync(FilePath("saved.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(FilePath("saved.mtproj")), vm.ErrorMessage);
        viewer.Presentation = "幅值 + 相位";
        foreach (var card in viewer.Cards) Check(card.Phase!, card.Channel, "相位");
        vm.DisposeSignals();
    }

    [Theory][InlineData(0, 0)][InlineData(0, 1)][InlineData(0, 2)]
    [InlineData(1, 0)][InlineData(1, 1)][InlineData(2, 0)][InlineData(2, 2)]
    public async Task ResetRestoresMainAndViewerAxesWithoutChangingResultsOrExport(int path, int kind)
    {
        var vm = await Open(path, kind);
        using ModalComparisonModel viewer = path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm);
        if (path == 0) { Assert.True(vm.PrepareCurrentDynamicsExport()); vm.SelectedExportContentKind = ExportContent.DynamicsComparison; }
        else { Assert.True(vm.PrepareCommonExport()); vm.SelectedExportContentKind = ExportContent.CommonCurves; }
        Assert.True(await vm.SaveProjectAsync(FilePath("zoom.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.ExportResultsAsync(FilePath("before.csv")), vm.ErrorMessage);
        var result = path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent;
        var plots = path == 0 ? new[] { vm.AnalysisResultPlot!, vm.AnalysisResidualPlot! } : new[] { vm.CommonFitPlot!, vm.CommonResidualPlot! };
        var command = path == 0 ? vm.ResetAnalysisZoomCommand : vm.ResetCommonZoomCommand;
        Assert.True(command.CanExecute(null));
        ZoomAndReset(plots, () => command.Execute(null));
        ZoomAndReset(viewer.Cards.SelectMany(c => new[] { c.Primary, c.Phase! }).ToArray(), () => viewer.ResetCommand.Execute(null));
        Assert.Same(result, path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent); Assert.False(vm.IsDirty);
        Assert.True(await vm.ExportResultsAsync(FilePath("after.csv")), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(FilePath("before.csv")), await File.ReadAllTextAsync(FilePath("after.csv")));
        Assert.True(await vm.OpenProjectAsync(FilePath("zoom.mtproj")), vm.ErrorMessage);
        Assert.True(command.CanExecute(null)); vm.NewProject(); Assert.False(command.CanExecute(null)); Assert.Empty(viewer.Cards);
        vm.DisposeSignals();
    }

    [Fact]
    public async Task SavedSingleAnalysisViewerAlsoKeepsUndefinedPhaseGaps()
    {
        var vm = await Open(0, 0); vm.AnalysisVersionName = "相位检查";
        Assert.True(vm.SaveSingleAnalysisVersion(), vm.ErrorMessage); vm.VersionB = vm.VersionA; vm.VersionCurve = "相位";
        Assert.True(vm.CanCompareSingleCurves);
        var plots = new[] { vm.VersionReconstructionPlot!, vm.CreateVersionPlotSnapshot() };
        foreach (var plot in plots)
        {
            var lines = plot.Series.Cast<LineSeries>().ToArray();
            Assert.All(lines[0].Points.Skip(250).Take(21), p => Assert.True(double.IsNaN(p.Y)));
            Assert.True(double.IsFinite(lines[0].Points[271].Y));
            Assert.All(lines.Skip(1).SelectMany(s => s.Points), p => Assert.True(double.IsNaN(p.Y)));
        }
        vm.DisposeSignals();
    }

    private static void ZoomAndReset(PlotModel[] plots, Action reset)
    {
        foreach (var p in plots) ((IPlotModel)p).Update(true);
        var original = plots.Select(p => p.Axes.Select(a => (a.ActualMinimum, a.ActualMaximum)).ToArray()).ToArray();
        plots[0].Axes[0].Zoom(original[0][0].ActualMinimum + 5, original[0][0].ActualMaximum - 5);
        foreach (var p in plots) p.Axes[1].Zoom(-10, 10);
        reset();
        for (var i = 0; i < plots.Length; i++)
        {
            ((IPlotModel)plots[i]).Update(true);
            for (var axis = 0; axis < 2; axis++)
            {
                Assert.Equal(original[i][axis].ActualMinimum, plots[i].Axes[axis].ActualMinimum);
                Assert.Equal(original[i][axis].ActualMaximum, plots[i].Axes[axis].ActualMaximum);
            }
        }
    }

    internal static void Check(PlotModel plot, ModalPlotChannel channel, string form)
    {
        var expected = new List<IReadOnlyList<FrfSample>> { channel.Input, channel.Samples };
        if (channel.OriginalSamples is { } original) expected.Add(original);
        var lines = plot.Series.Cast<LineSeries>().ToArray(); Assert.Equal(expected.Count, lines.Length);
        for (var line = 0; line < lines.Length; line++)
            for (var i = 0; i < expected[line].Count; i++)
            {
                var s = expected[line][i]; var y = lines[line].Points[i].Y;
                if (form == "相位" && s.Magnitude == 0) Assert.True(double.IsNaN(y), "Zero-magnitude phase must be a gap, not 0 degrees");
                else Assert.Equal(form switch { "相位" => s.Value.Phase * 180 / Math.PI, "实部" => s.Value.Real, "虚部" => s.Value.Imaginary, _ => s.Magnitude }, y);
            }
    }
    public void Dispose() => Directory.Delete(directory, true);
}
