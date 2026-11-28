using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Integration.Tests;

public sealed partial class RealModalWorkflowTests
{
    [Fact]
    public async Task ClearingSingleResultKeepsIdentificationSettingsForRescan()
    {
        var vm = await Prepare();
        vm.AdvancedIdentification = vm.ModalIdentificationMethods.Single(m => m.Method == ModalIdentificationMethod.VectorFitting);
        vm.AdvancedLowOrder = "6"; vm.AdvancedHighOrder = "unfinished";
        vm.AdvancedFrequencyTolerance = "2.5"; vm.AdvancedDampingTolerance = "15";
        vm.ClearAnalysisCommand.Execute(null);
        Assert.Null(vm.AdvancedModal);
        Assert.Equal(ModalIdentificationMethod.VectorFitting, vm.AdvancedIdentification.Method);
        Assert.Equal("6", vm.AdvancedLowOrder); Assert.Equal("unfinished", vm.AdvancedHighOrder);
        Assert.Equal("2.5", vm.AdvancedFrequencyTolerance); Assert.Equal("15", vm.AdvancedDampingTolerance);
        vm.DisposeSignals();
    }

    [Fact]
    public async Task MeasurementNavigationKeepsSingleIdentificationAndCandidateDrafts()
    {
        var vm = await Prepare(); var first = vm.CurrentMeasurement!.Id;
        var applied = vm.AdvancedModal!;
        vm.AdvancedRows[0].Included = !vm.AdvancedRows[0].Included;
        var included = vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToArray();
        vm.AdvancedCandidate = vm.AdvancedRows.Last(); var focus = vm.AdvancedCandidate!.Pole.Key;
        vm.AdvancedIdentification = vm.ModalIdentificationMethods.Single(m => m.Method == ModalIdentificationMethod.VectorFitting);
        vm.AdvancedLowOrder = "6"; vm.AdvancedHighOrder = "unfinished";
        vm.AdvancedFrequencyTolerance = "2.5"; vm.AdvancedDampingTolerance = "15";
        vm.SingleCandidateNoiseConfirmed = !vm.SingleCandidateNoiseConfirmed;
        var noise = vm.SingleCandidateNoiseConfirmed;
        vm.SingleCandidateFilter = "待复核"; vm.SingleCandidateAllOrders = true;
        Assert.True(vm.AddMeasurement()); var second = vm.CurrentMeasurement!.Id;
        vm.AdvancedHighOrder = "40";
        vm.SelectedMeasurement = vm.Measurements.Single(m => m.Id == first);
        Assert.Same(applied, vm.AdvancedModal);
        Assert.Equal(ModalIdentificationMethod.VectorFitting, vm.AdvancedIdentification.Method);
        Assert.Equal("6", vm.AdvancedLowOrder); Assert.Equal("unfinished", vm.AdvancedHighOrder);
        Assert.Equal("2.5", vm.AdvancedFrequencyTolerance); Assert.Equal("15", vm.AdvancedDampingTolerance);
        Assert.Equal(included, vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key));
        Assert.Equal(focus, vm.AdvancedCandidate!.Pole.Key); Assert.Equal(noise, vm.SingleCandidateNoiseConfirmed);
        Assert.Equal("待复核", vm.SingleCandidateFilter); Assert.True(vm.SingleCandidateAllOrders);
        Assert.True(vm.SingleScanPending); Assert.True(vm.SingleSelectionPending);
        Assert.False(vm.ReconstructAdvancedCommand.CanExecute(null));
        vm.SelectedMeasurement = vm.Measurements.Single(m => m.Id == second);
        Assert.Equal("40", vm.AdvancedHighOrder); Assert.Empty(vm.AdvancedRows);
        vm.SelectedMeasurement = vm.Measurements.Single(m => m.Id == first);
        Assert.True(await vm.SaveProjectAsync(PathOf("navigation.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathOf("navigation.mtproj")), vm.ErrorMessage);
        Assert.False(vm.SingleScanPending); Assert.False(vm.SingleSelectionPending);
        Assert.Equal(applied.Options.Method, vm.AdvancedIdentification.Method);
        Assert.Equal(applied.Selected.Select(p => p.PoleKey).Order(), vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).Order());
        vm.DisposeSignals();
    }

    [Fact]
    public async Task FreshMeasurementDoesNotInheritAnotherMeasurementsIdentificationDrafts()
    {
        var vm = await Prepare();
        vm.AdvancedLowOrder = "bad"; vm.AdvancedHighOrder = "36";
        vm.AdvancedFrequencyTolerance = "8"; vm.AdvancedDampingTolerance = "20";
        vm.SingleCandidateFilter = "不推荐"; vm.SingleCandidateAllOrders = true;
        Assert.True(vm.AddMeasurement());
        Assert.Equal("4", vm.AdvancedLowOrder); Assert.Equal("24", vm.AdvancedHighOrder);
        Assert.Equal("1", vm.AdvancedFrequencyTolerance); Assert.Equal("10", vm.AdvancedDampingTolerance);
        Assert.Equal("全部", vm.SingleCandidateFilter); Assert.False(vm.SingleCandidateAllOrders);
        Assert.False(vm.SingleCandidateNoiseConfirmed); Assert.Null(vm.AdvancedCandidate);
        vm.DisposeSignals();
    }
}

public sealed partial class CommonSearchWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task MeasurementNavigationKeepsCommonSearchDraftButReopeningRestoresAppliedSettings(bool matrix)
    {
        var vm = await Open(matrix); await Fit(vm, matrix);
        Assert.False(vm.HasError, vm.ErrorMessage); var applied = vm.CommonCurrent!;
        var editor = matrix ? vm.MatrixSearch : vm.SharedSearch;
        editor.Rows[0].MinimumHz = "unfinished"; editor.Rows[1].MaximumDampingPercent = "42";
        editor.FrequencyPercent = "15"; editor.ContinuePrevious = true;
        var rows = editor.Rows.ToArray(); var first = vm.CurrentMeasurement!.Id;
        var other = vm.Measurements.First(m => m.Id != first);
        vm.SelectedMeasurement = other;
        Assert.Equal(applied.Modes, vm.CommonCurrent!.Modes);
        Assert.Equal("unfinished", editor.Rows[0].MinimumHz);
        Assert.Equal("42", editor.Rows[1].MaximumDampingPercent); Assert.Equal("15", editor.FrequencyPercent);
        Assert.True(editor.ContinuePrevious); Assert.Same(rows[0], editor.Rows[0]);
        vm.SelectedMeasurement = vm.Measurements.Single(m => m.Id == first);
        Assert.Equal("unfinished", editor.Rows[0].MinimumHz);
        Assert.False((matrix ? vm.FitMatrixDynamicsCommand : vm.RefineSharedEqualCommand).CanExecute(null));
        Assert.True(await vm.SaveProjectAsync(PathFor("navigation.mtproj")), vm.ErrorMessage);
        Assert.Equal("unfinished", editor.Rows[0].MinimumHz);
        Assert.True(await vm.OpenProjectAsync(PathFor("navigation.mtproj")), vm.ErrorMessage);
        Assert.Empty(editor.Error); Assert.False(editor.ContinuePrevious);
        Assert.Equal(applied.Modes, vm.CommonCurrent!.Modes);
        vm.DisposeSignals();
    }
}
