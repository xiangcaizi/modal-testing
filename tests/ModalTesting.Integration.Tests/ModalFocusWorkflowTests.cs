using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot.Annotations;

namespace ModalTesting.Integration.Tests;

public sealed class ModalFocusWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-focus-").FullName;
    private string PathOf(string file) => Path.Combine(directory, file);

    [Fact]
    public async Task SingleFocusFollowsTheSamePoleWhenEarlierModesAreRemovedAndReadded()
    {
        var vm = await Open(ModalFocusFixture.Single());
        using var viewer = new SingleComparisonModel(vm);
        vm.SelectedEquivalentParameter = vm.CurrentEquivalentParameters[1];
        var key = SingleKey(vm); var frequency = vm.SelectedEquivalentParameter!.FrequencyHz;
        var first = vm.AdvancedModal!.Selected[0].PoleKey;
        vm.AdvancedRows.Single(r => r.Pole.Key == first).Included = false;
        await vm.ReconstructAdvancedAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Equal(key, SingleKey(vm)); Assert.Equal(1, vm.SelectedEquivalentParameter!.Number);
        Assert.Equal(frequency, viewer.SelectedMode!.FrequencyHz);
        Assert.Equal(frequency, Assert.Single(vm.AnalysisResultPlot!.Annotations.OfType<LineAnnotation>()).X);
        vm.AdvancedRows.Single(r => r.Pole.Key == first).Included = true;
        await vm.ReconstructAdvancedAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Equal(key, SingleKey(vm)); Assert.Equal(2, vm.SelectedEquivalentParameter!.Number);
        vm.DisposeSignals();
    }

    [Fact]
    public async Task RemovingTheFocusedSingleModeUsesCurrentFirstModeWithoutResurrectingOldFocus()
    {
        var vm = await Open(ModalFocusFixture.Single());
        vm.SelectedEquivalentParameter = vm.CurrentEquivalentParameters[1];
        var removed = SingleKey(vm);
        vm.AdvancedRows.Single(r => r.Pole.Key == removed).Included = false;
        await vm.ReconstructAdvancedAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        var fallback = vm.AdvancedModal!.Selected[0].PoleKey;
        Assert.Equal(fallback, SingleKey(vm));
        vm.AdvancedRows.Single(r => r.Pole.Key == removed).Included = true;
        await vm.ReconstructAdvancedAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Equal(fallback, SingleKey(vm));
        vm.DisposeSignals();
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task CommonFocusFollowsTheSamePoleWhenEarlierModesAreRemoved(bool matrix)
    {
        var vm = await Open(ModalFocusFixture.Common(matrix));
        using var viewer = new CommonComparisonModel(vm);
        vm.CommonMode = vm.CommonModes[1]; var key = vm.CommonModeKey;
        var first = vm.CommonModes[0].Key;
        if (matrix) vm.PolyCandidates.Single(r => r.Pole.Key == first).Included = false;
        else vm.SharedAdvancedRows.Single(r => r.Pole.Key == first).Included = false;
        if (matrix) await vm.ReconstructPolyreferenceAsync(); else await vm.ReconstructSharedAdvancedAsync();
        Assert.False(vm.HasError, vm.ErrorMessage); Assert.Equal(key, vm.CommonModeKey);
        Assert.Equal(key, viewer.SelectedModeKey); Assert.Equal(1, viewer.SelectedMode!.Number);
        vm.DisposeSignals();
    }

    [Theory][InlineData("single")][InlineData("shared")][InlineData("matrix")]
    public async Task DifferentInputDoesNotInheritARepeatedPoleKey(string kind)
    {
        var single = kind == "single"; var matrix = kind == "matrix";
        var vm = await Open(single ? ModalFocusFixture.Single() : ModalFocusFixture.Common(matrix));
        using ModalComparisonModel viewer = single ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm);
        viewer.SelectedMode = viewer.Modes.Last();
        var previousKey = single ? SingleKey(vm) : vm.CommonModeKey;
        var oldMode = viewer.SelectedMode;
        await new ProjectStore().SaveFileAsync(PathOf("other.mtproj"), single ? ModalFocusFixture.Single() : ModalFocusFixture.Common(matrix, matrix ? .0002 : .0001));
        Assert.True(await vm.OpenProjectAsync(PathOf("other.mtproj")), vm.ErrorMessage);
        Assert.Contains(previousKey, single ? vm.AdvancedModal!.Selected.Select(p => p.PoleKey) : vm.CommonModes.Select(m => m.Key));
        Assert.Equal(1, viewer.SelectedMode!.Number);
        Assert.NotSame(oldMode, viewer.SelectedMode);
        vm.DisposeSignals();
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task ReopeningSingleInputKeepsTheViewedModeAndItsCurveMarker(bool local)
    {
        var item = SharedModalFixture.Create()[2];
        var vm = await Open(local ? new([item], item.Definition.Id) : ModalFocusFixture.Single());
        try
        {
            if (local)
            {
                vm.AnalysisMethod = vm.AnalysisMethods[1];
                vm.AnalysisMinimum = "95"; vm.AnalysisMaximum = "205"; vm.AnalysisSeeds = "120,175";
                await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
            }
            using var viewer = new SingleComparisonModel(vm);
            Assert.True(viewer.Modes.Count > 1); viewer.SelectedMode = viewer.Modes.Last();
            var key = viewer.SelectedModeKey; var frequency = viewer.SelectedMode!.FrequencyHz;
            Assert.True(await vm.SaveProjectAsync(PathOf("viewed.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(PathOf("viewed.mtproj")), vm.ErrorMessage);
            Assert.Equal(key, viewer.SelectedModeKey); Assert.Equal(frequency, viewer.SelectedMode!.FrequencyHz);
            Assert.Equal(frequency, Assert.Single(vm.AnalysisResultPlot!.Annotations.OfType<LineAnnotation>(), a => Equals(a.Tag, "result-mode")).X);
            Assert.False(vm.IsDirty);
        }
        finally { vm.DisposeSignals(); }
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task LocalCommonModeFocusResetsForAnotherInputAndAfterClearing(bool spectral)
    {
        var first = SharedModalFixture.Create(spectral: spectral);
        var vm = await Open(new(first, first[0].Definition.Id, sharedModal: SharedModalFixture.Exact(first, spectral)));
        try
        {
            using var viewer = new CommonComparisonModel(vm);
            viewer.SelectedMode = viewer.Modes.Last(); Assert.Equal(2, vm.SelectedSharedMode!.Number);
            var next = SharedModalFixture.Create(spectral: spectral);
            await new ProjectStore().SaveFileAsync(PathOf("next.mtproj"), new(next, next[0].Definition.Id, sharedModal: SharedModalFixture.Exact(next, spectral)));
            Assert.True(await vm.OpenProjectAsync(PathOf("next.mtproj")), vm.ErrorMessage);
            Assert.Equal(1, vm.SelectedSharedMode!.Number); Assert.Equal(1, viewer.SelectedMode!.Number);
            Assert.Equal(vm.SelectedSharedMode.FrequencyHz, Assert.Single(vm.SharedFitPlot!.Annotations.OfType<LineAnnotation>(), a => Equals(a.Tag, "result-mode")).X);
            viewer.SelectedMode = viewer.Modes.Last();
            vm.ClearSharedCommand.Execute(null); Assert.Null(vm.SelectedSharedMode); Assert.Null(viewer.SelectedMode);
            Assert.True(await vm.OpenProjectAsync(PathOf("next.mtproj")), vm.ErrorMessage);
            Assert.Equal(1, vm.SelectedSharedMode!.Number); Assert.Equal(1, viewer.SelectedMode!.Number);
        }
        finally { vm.DisposeSignals(); }
    }

    private async Task<MainWindowViewModel> Open(ModalProject project)
    {
        await new ProjectStore().SaveFileAsync(PathOf("input.mtproj"), project);
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(PathOf("input.mtproj")), vm.ErrorMessage); return vm;
    }
    private static string SingleKey(MainWindowViewModel vm) => vm.CurrentModalParameters.Single(p => p.Number == vm.SelectedEquivalentParameter!.Number).PoleKey;
    public void Dispose() => Directory.Delete(directory, true);
}
