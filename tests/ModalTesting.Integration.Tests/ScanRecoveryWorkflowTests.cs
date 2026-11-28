using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;

namespace ModalTesting.Integration.Tests;

public sealed partial class RealModalWorkflowTests
{
    [Theory][InlineData(SingleModalResultKind.Original)][InlineData(SingleModalResultKind.ComplexRefinement)][InlineData(SingleModalResultKind.RealModal)]
    public async Task RecoverSingleScanKeepsSelectedResultCandidateDraftsSearchAndExport(SingleModalResultKind kind)
    {
        var vm = await Prepare(); await vm.FitRealModalAsync(); await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        Assert.False(vm.HasError, vm.ErrorMessage); Assert.True(vm.SelectSingleModalResult(kind));
        Assert.True(await vm.SaveProjectAsync(PathOf("before.mtproj")), vm.ErrorMessage);
        Assert.True(vm.PrepareCurrentDynamicsExport()); vm.SelectedExportContentKind = ExportContent.DynamicsComparison;
        Assert.True(await vm.ExportResultsAsync(PathOf("before.csv")), vm.ErrorMessage);
        var result = vm.AdvancedModal!; var rows = vm.AdvancedRows; var plot = vm.AnalysisResultPlot;
        vm.AdvancedRows[0].Included = !vm.AdvancedRows[0].Included;
        vm.AdvancedCandidate = vm.AdvancedRows.Last(); var focus = vm.AdvancedCandidate;
        vm.SingleCandidateAllOrders = true; vm.SingleCandidateFilter = "待复核";
        vm.SingleCandidateNoiseConfirmed = !vm.SingleCandidateNoiseConfirmed; var noise = vm.SingleCandidateNoiseConfirmed;
        vm.RealModalBoundRows[0].MinimumHz = "unfinished-real"; vm.ComplexBoundRows[0].MaximumHz = "unfinished-complex";
        var selected = rows.Select(r => r.Included).ToArray(); var real = vm.RealModalBoundRows; var complex = vm.ComplexBoundRows;
        var notifications = 0; vm.RestoreSingleScanSettingsCommand.CanExecuteChanged += (_, _) => notifications++;
        vm.AdvancedIdentification = vm.ModalIdentificationMethods.First(m => m.Method != result.Options.Method);
        vm.AnalysisMinimum = "unfinished"; vm.AnalysisMaximum = "61";
        vm.AdvancedLowOrder = "6"; vm.AdvancedHighOrder = "unfinished";
        vm.AdvancedFrequencyTolerance = "unfinished"; vm.AdvancedDampingTolerance = "20";
        Assert.True(notifications > 0); Assert.True(vm.RestoreSingleScanSettingsCommand.CanExecute(null));
        foreach (var category in new[] { "识别算法", "分析频段", "扫描阶次", "稳定判据" }) Assert.Contains(category, vm.SingleWorkflowStatus);
        Assert.True(vm.RestoreSingleScanSettings()); Assert.False(vm.SingleScanPending);
        Assert.False(vm.RestoreSingleScanSettingsCommand.CanExecute(null)); Assert.False(vm.RestoreSingleScanSettings());
        Assert.Same(result, vm.AdvancedModal); Assert.Same(rows, vm.AdvancedRows); Assert.Same(plot, vm.AnalysisResultPlot);
        Assert.Same(focus, vm.AdvancedCandidate); Assert.Equal(selected, vm.AdvancedRows.Select(r => r.Included));
        Assert.Equal("待复核", vm.SingleCandidateFilter); Assert.True(vm.SingleCandidateAllOrders); Assert.Equal(noise, vm.SingleCandidateNoiseConfirmed);
        Assert.Same(real, vm.RealModalBoundRows); Assert.Same(complex, vm.ComplexBoundRows);
        Assert.Equal("unfinished-real", real[0].MinimumHz); Assert.Equal("unfinished-complex", complex[0].MaximumHz);
        Assert.True(vm.SingleSelectionPending); Assert.False(vm.RefineSingleEqualCommand.CanExecute(null)); Assert.False(vm.IsDirty);
        Assert.Equal(ExportContent.DynamicsComparison, vm.SelectedExportContentKind);
        Assert.True(await vm.ExportResultsAsync(PathOf("after.csv")), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(PathOf("before.csv")), await File.ReadAllTextAsync(PathOf("after.csv")));
        Assert.True(await vm.SaveProjectAsync(PathOf("recovered.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathOf("recovered.mtproj")), vm.ErrorMessage);
        Assert.Equal(kind, vm.AdvancedModal!.CurrentResult); Assert.False(vm.SingleScanPending); Assert.False(vm.SingleSelectionPending);
        vm.DisposeSignals();
    }
}

public sealed partial class CommonSearchWorkflowTests
{
    [Theory][InlineData(false, false)][InlineData(false, true)][InlineData(true, false)][InlineData(true, true)]
    public async Task RecoverCommonScanKeepsResultCandidateDraftsSearchAndExport(bool matrix, bool refined)
    {
        var vm = await Open(matrix); await Fit(vm, matrix); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.True(vm.SelectCommonResult(refined ? matrix ? CommonModalResultKind.RealModal : CommonModalResultKind.ComplexRefinement : CommonModalResultKind.Original));
        Assert.True(await vm.SaveProjectAsync(PathFor("before.mtproj")), vm.ErrorMessage);
        Assert.True(vm.PrepareCommonExport()); vm.SelectedExportContentKind = ExportContent.CommonCurves;
        Assert.True(await vm.ExportResultsAsync(PathFor("before.csv")), vm.ErrorMessage);
        var result = vm.CommonCurrent!; var plot = vm.CommonFitPlot;
        var rows = matrix ? (object)vm.PolyCandidates : vm.SharedAdvancedRows;
        var search = matrix ? vm.MatrixSearch : vm.SharedSearch;
        search.ContinuePrevious = true; search.Rows[0].MinimumHz = "unfinished-search"; var bounds = search.Rows;
        if (matrix) { vm.PolyCandidate = vm.PolyCandidates.Last(); vm.PolyCandidates[0].Included = !vm.PolyCandidates[0].Included; }
        else { vm.SharedCandidate = vm.SharedAdvancedRows.Last(); vm.SharedAdvancedRows[0].Included = !vm.SharedAdvancedRows[0].Included; vm.SharedMinimumMac = "unfinished-policy"; vm.SharedCandidateAllOrders = true; vm.SharedCandidateFilter = "待复核"; }
        var focus = matrix ? vm.PolyCandidate!.Pole.Key : vm.SharedCandidate!.Pole.Key;
        var selected = matrix ? vm.PolyCandidates.Select(r => r.Included).ToArray() : vm.SharedAdvancedRows.Select(r => r.Included).ToArray();
        var ids = vm.SharedSelections.Where(r => r.IsSelected).Select(r => r.Id).ToHashSet();
        var notifications = 0; vm.RestoreCommonScanSettingsCommand.CanExecuteChanged += (_, _) => notifications++;
        vm.SharedSelections[0].IsSelected = false;
        vm.SharedMinimum = "unfinished"; vm.SharedMaximum = "301";
        if (matrix) { vm.PolyLowDegree = "unfinished"; vm.PolyHighDegree = "22"; vm.PolyFrequencyTolerance = "unfinished"; vm.PolyDampingTolerance = "20"; vm.PolyMac = "0.8"; vm.PolyTransitions = "3"; }
        else { vm.SharedLowOrder = "unfinished"; vm.SharedHighOrder = "22"; vm.SharedFrequencyTolerance = "unfinished"; vm.SharedDampingTolerance = "20"; vm.SharedStableTransitions = "3"; }
        Assert.True(notifications > 0); Assert.True(vm.RestoreCommonScanSettingsCommand.CanExecute(null));
        Assert.True(vm.RestoreCommonScanSettings()); Assert.False(vm.CommonScanPending);
        Assert.False(vm.RestoreCommonScanSettingsCommand.CanExecute(null)); Assert.False(vm.RestoreCommonScanSettings());
        Assert.Same(result, vm.CommonCurrent); Assert.Same(plot, vm.CommonFitPlot);
        Assert.Same(rows, matrix ? (object)vm.PolyCandidates : vm.SharedAdvancedRows);
        Assert.Equal(focus, matrix ? vm.PolyCandidate!.Pole.Key : vm.SharedCandidate!.Pole.Key);
        Assert.Equal(selected, matrix ? vm.PolyCandidates.Select(r => r.Included) : vm.SharedAdvancedRows.Select(r => r.Included));
        Assert.True(ids.SetEquals(vm.SharedSelections.Where(r => r.IsSelected).Select(r => r.Id)));
        Assert.False(matrix ? vm.MatrixConditionsConfirmed : vm.SharedReferenceConfirmed);
        Assert.Same(bounds, search.Rows); Assert.True(search.ContinuePrevious); Assert.Equal("unfinished-search", search.Rows[0].MinimumHz);
        if (!matrix) { Assert.Equal("unfinished-policy", vm.SharedMinimumMac); Assert.True(vm.SharedCandidatePolicyPending); Assert.Equal("待复核", vm.SharedCandidateFilter); Assert.True(vm.SharedCandidateAllOrders); }
        Assert.True(vm.CommonSelectionPending); Assert.False(vm.IsDirty);
        Assert.Equal(ExportContent.CommonCurves, vm.SelectedExportContentKind);
        Assert.True(await vm.ExportResultsAsync(PathFor("after.csv")), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(PathFor("before.csv")), await File.ReadAllTextAsync(PathFor("after.csv")));
        Assert.True(await vm.SaveProjectAsync(PathFor("recovered.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathFor("recovered.mtproj")), vm.ErrorMessage);
        Assert.Equal(result.Kind, vm.CommonCurrent!.Kind); Assert.Equal(result.Modes, vm.CommonModes); Assert.False(vm.CommonScanPending);
        vm.DisposeSignals();
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task CommonRecoveryRestoresTheAppliedSourceWithoutDeclaringMeasurementConditions(bool matrix)
    {
        var vm = await Open(matrix); var result = vm.CommonCurrent;
        vm.SharedSource = vm.MultiSources.Single(s => s.Kind == MultiModeSource.ImpactSpectra);
        Assert.True(vm.CommonScanPending); Assert.True(vm.RestoreCommonScanSettings());
        Assert.Equal(MultiModeSource.ImportedFrf, vm.SharedSource.Kind); Assert.False(vm.CommonScanPending);
        Assert.Same(result, vm.CommonCurrent); Assert.False(vm.SharedReferenceConfirmed);
        if (matrix) Assert.False(vm.MatrixConditionsConfirmed);
        Assert.True((matrix ? vm.ReconstructPolyCommand : vm.ReconstructSharedAdvancedCommand).CanExecute(null));
        vm.DisposeSignals();
    }

    [Fact]
    public void RecoveryWithoutAScanDoesNothing()
    {
        var vm = new MainWindowViewModel();
        Assert.False(vm.RestoreSingleScanSettingsCommand.CanExecute(null)); Assert.False(vm.RestoreCommonScanSettingsCommand.CanExecute(null));
        Assert.False(vm.RestoreSingleScanSettings()); Assert.False(vm.RestoreCommonScanSettings());
        vm.DisposeSignals();
    }
}
