using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Series;
using System.IO;

namespace ModalTesting.Integration.Tests;

public sealed partial class RealModalWorkflowTests
{
    [Theory]
    [InlineData(SingleModalResultKind.Original)]
    [InlineData(SingleModalResultKind.ComplexRefinement)]
    [InlineData(SingleModalResultKind.RealModal)]
    public async Task SingleViewerUsesCurrentSamplesInEveryFormAndKeepsParameterExport(SingleModalResultKind kind)
    {
        var vm = await Prepare(); await vm.FitRealModalAsync(); await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        vm.SelectedSingleModalResultKind = kind; Assert.Equal(kind, vm.AdvancedModal!.CurrentResult);
        using var viewer = new SingleComparisonModel(vm);
        Assert.IsAssignableFrom<ModalComparisonModel>(viewer);
        Assert.Equal(kind.ToString(), viewer.SelectedResultKey);
        var current = vm.AdvancedModal.CurrentSamples;
        foreach (var form in viewer.Presentations)
        {
            viewer.Presentation = form; var card = Assert.Single(viewer.Cards);
            Assert.Equal(current.Select(s => form switch { "相位" => s.Value.Phase * 180 / Math.PI, "实部" => s.Value.Real, "虚部" => s.Value.Imaginary, _ => s.Magnitude }),
                Assert.IsAssignableFrom<LineSeries>(card.Primary.Series[1]).Points.Select(p => p.Y));
            if (form == "幅值 + 相位") Assert.Equal(current.Select(s => s.Value.Phase * 180 / Math.PI), Assert.IsAssignableFrom<LineSeries>(card.Phase!.Series[1]).Points.Select(p => p.Y));
            else Assert.Null(card.Phase);
        }
        viewer.CompareOriginal = true;
        Assert.Equal(kind == SingleModalResultKind.Original ? 2 : 3, viewer.Cards[0].Primary.Series.Count);
        Assert.True(vm.PrepareCurrentDynamicsExport()); Assert.True(await vm.ExportResultsAsync(PathOf("viewer-parameters.csv")), vm.ErrorMessage);
        var csv = ExportCsv.Read(await File.ReadAllTextAsync(PathOf("viewer-parameters.csv")));
        foreach (var (p, i) in vm.CurrentEquivalentParameters.Select((p, i) => (p, i)))
        {
            Assert.Equal(p.FrequencyHz, csv[i].Number("固有频率 (Hz)"));
            if (p.MassKg is { } mass) Assert.Equal(mass, csv[i].Number("等效质量 m (kg)"));
            else Assert.Equal("", csv[i]["等效质量 m (kg)"]);
        }
        if (kind == SingleModalResultKind.RealModal) Assert.True(vm.CurrentEquivalentParameters[1].MassKg < 0);
    }

    [Fact]
    public async Task SingleViewerAndMainChartsKeepZoomAndMoveOnlyTheSelectedModeMarker()
    {
        var vm = await Prepare(); await vm.FitRealModalAsync(); using var viewer = new SingleComparisonModel(vm);
        viewer.Cards[0].Phase!.Axes[0].Zoom(26, 31); vm.AnalysisResultPlot!.Axes[0].Zoom(25, 32);
        var cards = viewer.Cards; var main = vm.AnalysisResultPlot;
        viewer.SelectedModeKey = vm.CurrentModalParameters[1].PoleKey;
        Assert.Equal(2, vm.SelectedEquivalentParameter!.Number); Assert.Same(cards, viewer.Cards); Assert.Same(main, vm.AnalysisResultPlot);
        var selectedItem = viewer.SelectedMode;
        foreach (var plot in new[] { cards[0].Primary, cards[0].Phase!, main, vm.AnalysisResidualPlot! })
            Assert.Equal(vm.SelectedEquivalentParameter.FrequencyHz, Assert.Single(plot.Annotations.OfType<LineAnnotation>()).X);
        viewer.SelectedResultKey = SingleModalResultKind.Original.ToString(); viewer.Presentation = "虚部";
        Assert.Same(selectedItem, viewer.SelectedMode);
        Assert.Equal(vm.SelectedEquivalentParameter.FrequencyHz, viewer.SelectedMode!.FrequencyHz);
        Check(viewer.Cards[0].Primary, 26, 31); Check(vm.AnalysisResultPlot!, 25, 32); Check(vm.AnalysisResidualPlot!, 25, 32);
        viewer.SelectedResultKey = SingleModalResultKind.RealModal.ToString();
        Assert.True(await vm.SaveProjectAsync(PathOf("viewer.mtproj"))); Assert.True(await vm.OpenProjectAsync(PathOf("viewer.mtproj")), vm.ErrorMessage);
        Assert.Equal(SingleModalResultKind.RealModal.ToString(), viewer.SelectedResultKey); Check(viewer.Cards[0].Primary, 26, 31);
        var other = PathOf("other-viewer.mtproj");
        await new ProjectStore().SaveFileAsync(other, RealModalFixture.Project(RealModalFixture.Create(false), drivingPoint: true));
        Assert.True(await vm.OpenProjectAsync(other), vm.ErrorMessage);
        Check(viewer.Cards[0].Primary, vm.AdvancedModal!.Options.MinimumHz, vm.AdvancedModal.Options.MaximumHz);
        vm.NewProject(); Assert.Empty(viewer.Cards); Assert.Empty(viewer.Results); Assert.False(viewer.ResetCommand.CanExecute(null)); Assert.Null(viewer.SelectedModeKey);
        static void Check(PlotModel plot, double low, double high)
        { ((IPlotModel)plot).Update(true); Assert.Equal(low, plot.Axes[0].ActualMinimum, 9); Assert.Equal(high, plot.Axes[0].ActualMaximum, 9); }
    }

    [Fact]
    public async Task RemovingTheActiveRefinementUpdatesOpenViewerAndClosingDetachesEvents()
    {
        var vm = await Prepare(); await vm.FitRealModalAsync(); var viewer = new SingleComparisonModel(vm);
        vm.ClearRealModalCommand.Execute(null);
        Assert.Equal(SingleModalResultKind.Original.ToString(), viewer.SelectedResultKey); Assert.Single(viewer.Results);
        Assert.False(viewer.CanCompareOriginal); Assert.Equal("原重构", viewer.Cards[0].Primary.Series[1].Title);
        var cards = viewer.Cards; var old = viewer.SelectedMode!.FrequencyHz; viewer.Dispose();
        vm.SelectedEquivalentParameter = vm.CurrentEquivalentParameters.Last(); vm.NewProject();
        Assert.Same(cards, viewer.Cards); Assert.Equal(old, Assert.Single(cards[0].Primary.Annotations.OfType<LineAnnotation>()).X);
        ((IPlotModel)cards[0].Phase!).Update(true); var min = cards[0].Phase!.Axes[0].ActualMinimum;
        cards[0].Primary.Axes[0].Zoom(26, 31); Assert.Equal(min, cards[0].Phase!.Axes[0].ActualMinimum);
    }
}
