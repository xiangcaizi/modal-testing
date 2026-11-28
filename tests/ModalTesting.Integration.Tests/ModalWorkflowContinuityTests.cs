using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class RealModalWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task ChangingSingleResultKeepsPreparedCurveExportAndUpdatesItImmediately(bool gallery)
    {
        var vm = await Prepare(); await vm.FitRealModalAsync(); await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        Assert.True(vm.PrepareCurrentDynamicsExport()); vm.SelectedExportContentKind = ExportContent.DynamicsComparison;
        using var viewer = new SingleComparisonModel(vm);
        foreach (var kind in new[] { SingleModalResultKind.RealModal, SingleModalResultKind.Original, SingleModalResultKind.ComplexRefinement })
        {
            if (gallery) viewer.SelectedResultKey = kind.ToString(); else vm.SelectedSingleModalResultKind = kind;
            var expected = kind switch { SingleModalResultKind.RealModal => DynamicsResultSelection.RealModal, SingleModalResultKind.ComplexRefinement => DynamicsResultSelection.Refinement, _ => DynamicsResultSelection.Original };
            Assert.Equal(expected, vm.SelectedDynamicsResult.Kind);
            Assert.Equal(ExportContent.DynamicsComparison, vm.SelectedExportContentKind);
            var result = vm.AdvancedModal!; var path = PathOf($"prepared-{kind}.csv");
            Assert.True(await vm.ExportResultsAsync(path), vm.ErrorMessage);
            Assert.Equal(ExportContent.DynamicsComparison, vm.SelectedExportContentKind);
            var rows = ExportCsv.Read(await File.ReadAllTextAsync(path));
            Assert.Equal(result.CurrentSamples.Select(s => s.Value.Real), rows.Select(r => r.Number("模型频响实部 (m/N)")));
            var origin = kind switch { SingleModalResultKind.RealModal => "实模态动力学结果", SingleModalResultKind.ComplexRefinement => "复数精修结果", _ => "原识别结果" };
            Assert.Equal(origin, Assert.Single(rows.Select(r => r["结果来源"]).Distinct()));
        }
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task SingleRefinementRemovalPreservesAllUnsubmittedDraftsAndPreparedExport(bool real)
    {
        var vm = await Prepare(); await vm.FitRealModalAsync(); await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        vm.SelectedSingleModalResultKind = real ? SingleModalResultKind.RealModal : SingleModalResultKind.ComplexRefinement;
        Assert.True(vm.PrepareCurrentDynamicsExport()); vm.SelectedExportContentKind = ExportContent.DynamicsComparison;
        var original = vm.AdvancedModal!; var candidates = vm.AdvancedRows;
        vm.AdvancedRows[0].Included = !vm.AdvancedRows[0].Included;
        vm.AdvancedHighOrder = "unfinished"; vm.AnalysisMinimum = "23.456";
        vm.RealModalBoundRows[0].MinimumHz = "draft-real"; vm.ComplexBoundRows[0].MaximumHz = "draft-complex";
        vm.RealModalNonnegative = true; vm.RealModalReverseForce = true;
        var realRows = vm.RealModalBoundRows; var complexRows = vm.ComplexBoundRows;
        var command = real ? vm.ClearRealModalCommand : vm.ClearSingleRefinementCommand;
        Assert.True(command.CanExecute(null)); command.Execute(null);
        Assert.Same(candidates, vm.AdvancedRows); Assert.True(vm.SingleSelectionPending); Assert.True(vm.SingleScanPending);
        Assert.Equal("unfinished", vm.AdvancedHighOrder); Assert.Equal("23.456", vm.AnalysisMinimum);
        Assert.Same(realRows, vm.RealModalBoundRows); Assert.Same(complexRows, vm.ComplexBoundRows);
        Assert.Equal("draft-real", vm.RealModalBoundRows[0].MinimumHz); Assert.Equal("draft-complex", vm.ComplexBoundRows[0].MaximumHz);
        Assert.True(vm.RealModalNonnegative); Assert.True(vm.RealModalReverseForce);
        Assert.Equal(!real, vm.HasRealModal); Assert.Equal(real, vm.HasSingleRefinement);
        Assert.Equal(original.Selected, vm.AdvancedModal!.Selected); Assert.Equal(SingleModalResultKind.Original, vm.AdvancedModal.CurrentResult);
        Assert.Equal(DynamicsResultSelection.Original, vm.SelectedDynamicsResult.Kind); Assert.Equal(ExportContent.DynamicsComparison, vm.SelectedExportContentKind);
        Assert.True(await vm.ExportResultsAsync(PathOf("after-remove.csv")), vm.ErrorMessage);
        var rows = ExportCsv.Read(await File.ReadAllTextAsync(PathOf("after-remove.csv")));
        Assert.Equal(original.Samples.Select(s => s.Value.Real), rows.Select(r => r.Number("模型频响实部 (m/N)")));
        Assert.True(await vm.SaveProjectAsync(PathOf("removed.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathOf("removed.mtproj")), vm.ErrorMessage);
        Assert.Equal(!real, vm.HasRealModal); Assert.Equal(real, vm.HasSingleRefinement); Assert.False(vm.SingleScanPending);
    }
}

public sealed partial class CommonSearchWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task CommonViewerSwitchAndRemovalKeepPreparedCurveExport(bool matrix)
    {
        var vm = await Open(matrix); await Fit(vm, matrix);
        Assert.True(vm.PrepareCommonExport()); vm.SelectedExportContentKind = ExportContent.CommonCurves;
        using var viewer = new CommonComparisonModel(vm);
        foreach (var kind in new[] { CommonModalResultKind.Original, matrix ? CommonModalResultKind.RealModal : CommonModalResultKind.ComplexRefinement })
        {
            viewer.SelectedResultKey = kind.ToString();
            Assert.Equal(kind, vm.SelectedCommonExportResult.Kind); Assert.Equal(ExportContent.CommonCurves, vm.SelectedExportContentKind);
        }
        var editor = matrix ? vm.MatrixSearch : vm.SharedSearch; editor.Rows[0].MinimumHz = "draft";
        vm.ClearCommonRefinementCommand.Execute(null);
        Assert.Equal("draft", editor.Rows[0].MinimumHz); Assert.Equal(ExportContent.CommonCurves, vm.SelectedExportContentKind);
        Assert.Equal(CommonModalResultKind.Original, vm.SelectedCommonExportResult.Kind);
        Assert.True(await vm.ExportResultsAsync(PathFor("common-after-remove.csv")), vm.ErrorMessage);
        var rows = ExportCsv.Read(await File.ReadAllTextAsync(PathFor("common-after-remove.csv")));
        Assert.All(rows, r => Assert.Equal("原重构", r["结果来源"]));
    }
}
