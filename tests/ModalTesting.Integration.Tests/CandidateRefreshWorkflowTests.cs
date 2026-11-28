using System.IO;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Storage.Exports;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class RealModalWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task ReviewingSingleCandidatesKeepsFitDraftsAndPreparedCurveExport(bool cancel)
    {
        var vm = await Prepare(); await vm.FitRealModalAsync(); await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        vm.SelectedSingleModalResultKind = SingleModalResultKind.RealModal;
        Assert.True(vm.PrepareCurrentDynamicsExport()); vm.SelectedExportContentKind = ExportContent.DynamicsComparison;
        var before = vm.AdvancedModal!;
        vm.RealModalBoundRows[0].MinimumHz = "unfinished-real"; vm.ComplexBoundRows[0].MaximumHz = "unfinished-complex";
        vm.RealModalReverseForce = true; vm.SingleNoiseConfirmed = true;
        vm.AdvancedRows[0].Included = !vm.AdvancedRows[0].Included;
        var selected = vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToArray();
        vm.SingleCandidateAllOrders = true; vm.AdvancedCandidate = vm.AdvancedRows.Last(); var focus = vm.AdvancedCandidate!.Pole.Key;
        vm.SingleCandidateNoiseConfirmed = true;
        await vm.ReviewSingleCandidatesAsync(new(cancel)); Assert.False(vm.HasError, vm.ErrorMessage);
        if (cancel) Assert.Same(before, vm.AdvancedModal);
        else Assert.True(vm.AdvancedModal!.CandidateReview!.Data.Options.NoiseAssumptionsConfirmed);
        Assert.Equal(JsonSerializer.Serialize(before.RealModal!.Data), JsonSerializer.Serialize(vm.AdvancedModal!.RealModal!.Data));
        Assert.Equal(JsonSerializer.Serialize(before.Refinement!.Data), JsonSerializer.Serialize(vm.AdvancedModal.Refinement!.Data));
        Assert.Equal(before.CurrentResult, vm.AdvancedModal.CurrentResult);
        Assert.Equal("unfinished-real", vm.RealModalBoundRows[0].MinimumHz); Assert.Equal("unfinished-complex", vm.ComplexBoundRows[0].MaximumHz);
        Assert.True(vm.RealModalReverseForce); Assert.True(vm.SingleNoiseConfirmed);
        Assert.Equal(selected, vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key));
        Assert.Equal(focus, vm.AdvancedCandidate!.Pole.Key); Assert.True(vm.SingleCandidateAllOrders);
        Assert.Equal(ExportContent.DynamicsComparison, vm.SelectedExportContentKind);
        Assert.True(await vm.ExportResultsAsync(PathOf("review-curves.csv")), vm.ErrorMessage);
        var rows = ExportCsv.Read(await File.ReadAllTextAsync(PathOf("review-curves.csv")));
        Assert.Equal(before.CurrentSamples.Select(s => s.Value.Real), rows.Select(r => r.Number("模型频响实部 (m/N)")));
        Assert.True(await vm.SaveProjectAsync(PathOf("review.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathOf("review.mtproj")), vm.ErrorMessage);
        Assert.Equal(before.CurrentResult, vm.AdvancedModal!.CurrentResult); Assert.False(vm.SingleSelectionPending);
        vm.DisposeSignals();
    }
}

public sealed partial class CommonSearchWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task ReviewingCommonCandidatesKeepsInputDraftsFocusAndPreparedCurveExport(bool cancel)
    {
        var vm = await Open(false); await Fit(vm, false); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.True(vm.PrepareCommonExport()); vm.SelectedExportContentKind = ExportContent.CommonCurves;
        var before = vm.AdvancedSharedModal!;
        vm.SharedSearch.Rows[0].MinimumHz = "unfinished"; vm.SharedSearch.ContinuePrevious = true;
        vm.SharedNoiseAssumptionsConfirmed = !vm.SharedNoiseAssumptionsConfirmed; var noise = vm.SharedNoiseAssumptionsConfirmed;
        vm.SharedHighOrder = "unfinished-order"; vm.SharedMinimum = "unfinished-band";
        vm.SharedSelections[0].IsSelected = !vm.SharedSelections[0].IsSelected;
        var inputs = vm.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).ToArray();
        vm.SharedAdvancedRows[0].Included = !vm.SharedAdvancedRows[0].Included;
        var selected = vm.SharedAdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToArray();
        vm.SharedCandidateAllOrders = true; vm.SharedCandidate = vm.SharedAdvancedRows.Last(); var focus = vm.SharedCandidate!.Pole.Key;
        vm.SharedCandidateNoiseConfirmed = true;
        await vm.AssessSharedConsistencyAsync(new(cancel)); Assert.False(vm.HasError, vm.ErrorMessage);
        if (cancel) Assert.Same(before, vm.AdvancedSharedModal);
        else Assert.True(vm.AdvancedSharedModal!.Consistency!.Review!.Options.NoiseAssumptionsConfirmed);
        Assert.Equal(JsonSerializer.Serialize(before.Refinement!.Data), JsonSerializer.Serialize(vm.AdvancedSharedModal!.Refinement!.Data));
        Assert.Equal(before.CurrentResult, vm.AdvancedSharedModal.CurrentResult);
        Assert.Equal("unfinished", vm.SharedSearch.Rows[0].MinimumHz); Assert.True(vm.SharedSearch.ContinuePrevious);
        Assert.Equal(noise, vm.SharedNoiseAssumptionsConfirmed);
        Assert.Equal("unfinished-order", vm.SharedHighOrder); Assert.Equal("unfinished-band", vm.SharedMinimum);
        Assert.Equal(inputs, vm.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id));
        Assert.Equal(selected, vm.SharedAdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key));
        Assert.Equal(focus, vm.SharedCandidate!.Pole.Key); Assert.True(vm.SharedCandidateAllOrders);
        Assert.Equal(ExportContent.CommonCurves, vm.SelectedExportContentKind);
        Assert.True(await vm.ExportResultsAsync(PathFor("review-curves.csv")), vm.ErrorMessage);
        Assert.True(await vm.SaveProjectAsync(PathFor("review.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathFor("review.mtproj")), vm.ErrorMessage);
        Assert.Equal(before.CurrentResult, vm.AdvancedSharedModal!.CurrentResult); Assert.False(vm.CommonSelectionPending);
        vm.DisposeSignals();
    }
}
