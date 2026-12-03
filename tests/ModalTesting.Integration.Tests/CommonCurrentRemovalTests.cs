using ModalTesting.Core.Models;
using ModalTesting.Storage.Exports;

namespace ModalTesting.Integration.Tests;

public sealed partial class CommonCurrentWorkflowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OriginalCannotRemoveHiddenRefinementAndBothExportEntrypointsAgree(bool matrix)
    {
        var vm = await Open(matrix);
        var refinedKind = matrix ? CommonModalResultKind.RealModal : CommonModalResultKind.ComplexRefinement;
        Assert.True(vm.SelectCommonResult(CommonModalResultKind.Original));
        var savedResult = matrix ? (object)vm.Polyreference! : vm.AdvancedSharedModal!;
        var dirty = vm.IsDirty;
        Assert.False(vm.ClearCommonRefinementCommand.CanExecute(null));
        vm.ClearCommonRefinementCommand.Execute(null);
        Assert.Same(savedResult, matrix ? (object)vm.Polyreference! : vm.AdvancedSharedModal!);
        Assert.Equal(dirty, vm.IsDirty);
        Assert.Contains(vm.CommonResults, r => r.Kind == refinedKind);

        Assert.True(vm.SelectCommonResult(refinedKind));
        Assert.True(vm.ClearCommonRefinementCommand.CanExecute(null));
        var modes = vm.CommonModes.ToArray();
        (matrix ? vm.ExportPolyCommand : vm.ExportSharedAdvancedCommand).Execute(null);
        Assert.Equal(ExportContent.CommonParameters, vm.SelectedExportContentKind);
        Assert.Equal(refinedKind, vm.SelectedCommonExportResultKind);
        Assert.True(await vm.ExportResultsAsync(FilePath("from-identification.csv")), vm.ErrorMessage);
        Assert.True(vm.PrepareCommonExport());
        Assert.True(await vm.ExportResultsAsync(FilePath("from-current.csv")), vm.ErrorMessage);
        Assert.Equal(await System.IO.File.ReadAllTextAsync(FilePath("from-identification.csv")),
            await System.IO.File.ReadAllTextAsync(FilePath("from-current.csv")));
        Assert.Equal(modes, vm.CommonModes);

        vm.ClearCommonRefinementCommand.Execute(null);
        Assert.False(vm.ClearCommonRefinementCommand.CanExecute(null));
        Assert.Equal(CommonModalResultKind.Original, vm.CommonCurrent!.Kind);
        Assert.Single(vm.CommonResults);
        Assert.True(await vm.SaveProjectAsync(FilePath("current-only-removed.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(FilePath("current-only-removed.mtproj")), vm.ErrorMessage);
        Assert.Single(vm.CommonResults);
        Assert.False(vm.ClearCommonRefinementCommand.CanExecute(null));
    }
}
