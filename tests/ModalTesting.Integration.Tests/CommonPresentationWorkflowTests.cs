using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Series;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class CommonCurrentWorkflowTests
{
    [Theory]
    [InlineData(false, CommonModalResultKind.Original)]
    [InlineData(false, CommonModalResultKind.ComplexRefinement)]
    [InlineData(true, CommonModalResultKind.Original)]
    [InlineData(true, CommonModalResultKind.RealModal)]
    public async Task AllChannelPlotsUseCurrentSignedSamplesAndSelectedMode(bool matrix, CommonModalResultKind kind)
    {
        var vm = await Open(matrix); Assert.True(vm.SelectCommonResult(kind));
        using var gallery = new CommonComparisonModel(vm);
        Assert.Equal(vm.CommonChannels.Count, gallery.Cards.Count);
        foreach (var card in gallery.Cards)
        {
            var channel = vm.CommonChannels.Single(c => c.Definition.Id == card.Channel.Definition.Id);
            var magnitude = Assert.IsAssignableFrom<LineSeries>(card.Primary.Series[1]);
            Assert.Equal(channel.Samples.Select(s => s.Magnitude), magnitude.Points.Select(p => p.Y));
            Assert.Equal(channel.Samples.Select(s => s.Value.Phase * 180 / Math.PI), Assert.IsAssignableFrom<LineSeries>(card.Phase!.Series[1]).Points.Select(p => p.Y));
            Assert.Equal(channel.Response + " ← " + channel.Excitation, card.Title);
        }
        vm.CommonMode = vm.CommonModes.Last();
        foreach (var plot in gallery.Cards.SelectMany(c => new[] { c.Primary, c.Phase! }).Append(vm.CommonFitPlot!))
            Assert.Equal(vm.CommonMode.FrequencyHz, Assert.Single(plot.Annotations.OfType<LineAnnotation>()).X);
        gallery.Presentation = "虚部";
        Assert.All(gallery.Cards, c => { Assert.Null(c.Phase); Assert.Equal(c.Channel.Samples.Select(s => s.Value.Imaginary), Assert.IsAssignableFrom<LineSeries>(c.Primary.Series[1]).Points.Select(p => p.Y)); });
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task FrequencyZoomLinksAllChartsAndSurvivesModeResultAndPresentationChanges(bool matrix)
    {
        var vm = await Open(matrix); using var gallery = new CommonComparisonModel(vm);
        var low = vm.CommonCurrent!.MinimumHz; var high = vm.CommonCurrent.MaximumHz;
        var start = low + (high - low) * .2; var end = low + (high - low) * .6;
        foreach (var card in gallery.Cards) { ((IPlotModel)card.Primary).Update(true); ((IPlotModel)card.Phase!).Update(true); }
        gallery.Cards[0].Primary.Axes[0].Zoom(start, end);
        CheckRange();
        var plots = gallery.Cards; vm.CommonMode = vm.CommonModes.Last(); Assert.Same(plots, gallery.Cards); CheckRange();
        var selectedItem = gallery.SelectedMode;
        Assert.True(vm.SelectCommonResult(matrix ? CommonModalResultKind.RealModal : CommonModalResultKind.ComplexRefinement)); CheckRange();
        Assert.Same(selectedItem, gallery.SelectedMode); Assert.Equal(vm.CommonMode!.FrequencyHz, gallery.SelectedMode!.FrequencyHz);
        vm.CommonCompareOriginal = true; Assert.All(gallery.Cards, c => Assert.Equal(3, c.Primary.Series.Count)); CheckRange();
        gallery.Presentation = "实部"; CheckRange();
        gallery.ResetCommand.Execute(null); start = low; end = high; CheckRange();
        Assert.True(await vm.SaveProjectAsync(FilePath("gallery.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(FilePath("gallery.mtproj")), vm.ErrorMessage);
        Assert.All(gallery.Cards, c => Assert.Equal(vm.CommonCurrent.Label, c.Primary.Series[1].Title));
        vm.NewProject(); Assert.Empty(gallery.Cards); Assert.False(gallery.ResetCommand.CanExecute(null));
        void CheckRange()
        {
            foreach (var card in gallery.Cards)
                foreach (var plot in card.Phase is null ? new[] { card.Primary } : new[] { card.Primary, card.Phase })
                { ((IPlotModel)plot).Update(true); Assert.Equal(start, plot.Axes[0].ActualMinimum, 9); Assert.Equal(end, plot.Axes[0].ActualMaximum, 9); }
        }
    }

    [Fact]
    public async Task ClosingGalleryDetachesFromSourceAndOldAxisEvents()
    {
        var vm = await Open(true); var gallery = new CommonComparisonModel(vm); var cards = gallery.Cards;
        var unchanged = vm.CommonMode!.FrequencyHz; gallery.Dispose();
        vm.CommonMode = vm.CommonModes.Last();
        Assert.Equal(unchanged, Assert.Single(cards[0].Primary.Annotations.OfType<LineAnnotation>()).X);
        vm.NewProject(); Assert.Same(cards, gallery.Cards);
    }

    [Theory][InlineData(1)][InlineData(3)]
    public async Task GalleryIncludesAllMatrixCombinationsAndResetsZoomForDifferentInputs(int dofs)
    {
        var vm = await Open(true); using var gallery = new CommonComparisonModel(vm);
        gallery.Cards[0].Primary.Axes[0].Zoom(20, 40);
        var path = FilePath("other-matrix.mtproj");
        await new ProjectStore().SaveFileAsync(path, MatrixDynamicsFixture.Project(MatrixDynamicsFixture.Create(dofs: dofs)));
        Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
        Assert.Equal(dofs*dofs, gallery.Cards.Count);
        Assert.Equal(dofs*dofs, gallery.Cards.Select(c => c.Title).Distinct().Count());
        foreach (var card in gallery.Cards)
        {
            ((IPlotModel)card.Primary).Update(true);
            Assert.Equal(vm.CommonCurrent!.MinimumHz, card.Primary.Axes[0].ActualMinimum);
            Assert.Equal(vm.CommonCurrent.MaximumHz, card.Primary.Axes[0].ActualMaximum);
        }
    }
}
