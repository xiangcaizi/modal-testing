using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Storage.Exports;

namespace ModalTesting.Integration.Tests;

public sealed partial class MatrixDynamicsWorkflowTests
{
    [Theory][InlineData(CommonModalResultKind.Original)][InlineData(CommonModalResultKind.RealModal)]
    public async Task MatrixPanelRemovalKeepsReconstructionAndUnfinishedSearch(CommonModalResultKind current)
    {
        var vm = await Prepare();
        Assert.True(vm.SelectCommonResult(current));
        var baseline = vm.Polyreference!.Reconstruction;
        vm.MatrixSearch.Rows[0].MinimumHz = "unfinished";
        Assert.True(vm.ClearMatrixDynamicsCommand.CanExecute(null));
        Assert.Equal(current == CommonModalResultKind.RealModal, vm.ClearCommonRefinementCommand.CanExecute(null));
        vm.ClearMatrixDynamicsCommand.Execute(null);
        Assert.Null(vm.MatrixDynamics);
        Assert.Same(baseline, vm.Polyreference!.Reconstruction);
        Assert.Equal("unfinished", vm.MatrixSearch.Rows[0].MinimumHz);
        Assert.False(vm.ClearMatrixDynamicsCommand.CanExecute(null));
        Assert.False(vm.ExportMatrixDynamicsCommand.CanExecute(null));
        Assert.False(vm.MatrixSearch.CanContinue);
        Assert.Equal(CommonModalResultKind.Original, vm.CommonCurrent!.Kind);
        Assert.True(await vm.SaveProjectAsync(PathOf("removed-panel.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathOf("removed-panel.mtproj")), vm.ErrorMessage);
        Assert.Null(vm.MatrixDynamics); Assert.NotNull(vm.CommonCurrent);
    }

    [Fact]
    public async Task RefinementPanelAndCurrentResultExportUseTheSameResultAndColumns()
    {
        var vm = await Prepare();
        Assert.True(vm.SelectCommonResult(CommonModalResultKind.Original));
        vm.ExportMatrixDynamicsCommand.Execute(null);
        Assert.Equal(ExportSource.PolyreferenceModes, vm.SelectedExportSource!.Kind);
        Assert.Equal(CommonModalResultKind.RealModal, vm.SelectedCommonResultKind);
        Assert.Equal(ExportContent.CommonParameters, vm.SelectedExportContentKind);
        Assert.False(vm.ShowStandardExportOptions);
        Assert.DoesNotContain(vm.ExportSources, s => s.Kind == ExportSource.MatrixDynamics);
        Assert.True(await vm.ExportResultsAsync(PathOf("panel.csv")), vm.ErrorMessage);
        Assert.True(vm.PrepareCommonExport());
        Assert.True(await vm.ExportResultsAsync(PathOf("current.csv")), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(PathOf("panel.csv")), await File.ReadAllTextAsync(PathOf("current.csv")));
    }
}

public sealed partial class CommonCurrentWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task CommonParameterExportHidesUnrelatedCurveUnitsAndShowsResultReview(bool matrix)
    {
        var vm = await Open(matrix);
        Assert.True(vm.SelectCommonResult(vm.CommonResults.Last().Kind));
        Assert.True(vm.PrepareCommonExport());
        Assert.False(vm.ShowStandardExportOptions);
        Assert.Contains(vm.CommonCurrent!.Review, vm.ExportSummary);
        vm.SelectedExportContentKind = ExportContent.CommonCurves;
        Assert.False(vm.ShowStandardExportOptions);
    }
}
