using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Integration.Tests;

public sealed partial class CommonCurrentWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task UnconfirmedCommonScanExplainsWhyStartIsDisabled(bool matrix)
    {
        var vm = await Open(matrix); var result = vm.CommonCurrent;
        if (matrix) vm.MatrixConditionsConfirmed = false; else vm.SharedReferenceConfirmed = false;
        var command = matrix ? vm.ScanPolyCommand : vm.ScanSharedAdvancedCommand;
        Assert.False(command.CanExecute(null));
        Assert.Contains("确认", matrix ? vm.PolyInputError : vm.SharedInputError);
        Assert.Equal(matrix ? vm.PolyInputError : vm.SharedInputError, vm.CommonInputError);
        vm.CommonWorkflowStep = 1; vm.CommonInputsCommand.Execute(null); Assert.Equal(0, vm.CommonWorkflowStep);
        Assert.False(matrix ? vm.MatrixConditionsConfirmed : vm.SharedReferenceConfirmed);
        if (matrix) vm.MatrixConditionsConfirmed = true; else vm.SharedReferenceConfirmed = true;
        Assert.True(command.CanExecute(null)); Assert.Same(result, vm.CommonCurrent); Assert.False(vm.IsDirty);
        vm.DisposeSignals();
    }

    [Theory]
    [InlineData(false, CommonModalResultKind.Original)][InlineData(false, CommonModalResultKind.ComplexRefinement)]
    [InlineData(true, CommonModalResultKind.Original)][InlineData(true, CommonModalResultKind.RealModal)]
    public async Task MissingDeclarationPreservesCurrentResultExportsAndMethodDraft(bool matrix, CommonModalResultKind kind)
    {
        var vm = await Open(matrix); Assert.True(vm.SelectCommonResult(kind));
        Assert.True(await vm.SaveProjectAsync(FilePath("confirmed.mtproj")), vm.ErrorMessage);
        var result = vm.CommonCurrent; Assert.True(vm.PrepareCommonExport());
        Assert.True(await vm.ExportResultsAsync(FilePath("before.csv")), vm.ErrorMessage);
        if (matrix) vm.MatrixConditionsConfirmed = false; else vm.SharedReferenceConfirmed = false;
        Assert.True(await vm.ExportResultsAsync(FilePath("after.csv")), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(FilePath("before.csv")), await File.ReadAllTextAsync(FilePath("after.csv")));
        Assert.Same(result, vm.CommonCurrent); Assert.False(vm.IsDirty);
        var method = vm.CommonMethod; vm.CommonMethod = vm.CommonMethods[0]; vm.CommonMethod = method;
        Assert.Contains("确认", vm.CommonInputError); Assert.False(matrix ? vm.MatrixConditionsConfirmed : vm.SharedReferenceConfirmed);
        Assert.True(await vm.SaveProjectAsync(FilePath("pending.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(FilePath("pending.mtproj")), vm.ErrorMessage);
        Assert.Empty(vm.CommonInputError); Assert.Equal(kind, vm.SelectedCommonResult.Kind); vm.DisposeSignals();
    }
}

public sealed partial class SharedModalWorkflowTests
{
    [Theory][InlineData(false, "seeds")][InlineData(true, "seeds")]
    [InlineData(false, "band")][InlineData(true, "count")]
    public async Task InvalidLocalCommonInputDisablesFitBeforeSubmitting(bool spectral, string field)
    {
        var vm = await Open(spectral, result: true); var result = vm.SharedModal;
        Assert.True(vm.FitSharedCommand.CanExecute(null));
        var notifications = 0; vm.FitSharedCommand.CanExecuteChanged += (_, _) => notifications++;
        if (field == "seeds") vm.SharedSeeds = "120, bad";
        else if (field == "count") vm.SharedSeeds = "120";
        else vm.SharedMinimum = "NaN";
        Assert.False(vm.FitSharedCommand.CanExecute(null)); Assert.True(notifications > 0);
        Assert.NotEmpty(vm.SharedLocalInputError);
        Assert.Same(result, vm.SharedModal); Assert.False(vm.IsDirty);
        vm.SharedSeeds = "120,175"; vm.SharedMinimum = "95";
        Assert.True(vm.FitSharedCommand.CanExecute(null)); vm.DisposeSignals();
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task LocalInputErrorKeepsSavedResultsAndExports(bool spectral)
    {
        var vm = await Open(spectral, result: true); var result = vm.SharedModal;
        vm.ExportSharedCommand.Execute(null); Assert.True(await vm.ExportResultsAsync(PathFor("before.csv")), vm.ErrorMessage);
        vm.SharedSeeds = "120,NaN"; Assert.Contains("第 2 个初始频率", vm.SharedLocalInputError);
        await vm.FitSharedAsync(); Assert.Contains(vm.SharedLocalInputError, vm.ErrorMessage);
        Assert.False(vm.IsBusy); Assert.False(vm.IsDirty); Assert.Same(result, vm.SharedModal);
        Assert.True(await vm.ExportResultsAsync(PathFor("after.csv")), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(PathFor("before.csv")), await File.ReadAllTextAsync(PathFor("after.csv")));
        Assert.True(await vm.SaveProjectAsync(PathFor("pending.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathFor("pending.mtproj")), vm.ErrorMessage);
        Assert.Empty(vm.SharedLocalInputError); Assert.True(vm.FitSharedCommand.CanExecute(null)); vm.DisposeSignals();
    }
}

public sealed partial class CmifWorkflowTests
{
    [Theory][InlineData("text")][InlineData("band")][InlineData("matrix")]
    public async Task InvalidCmifInputDisablesCalculateBeforeSubmitting(string field)
    {
        var vm = await Calculate(); Assert.True(await vm.SaveProjectAsync(ProjectPath)); var result = vm.Cmif;
        Assert.True(vm.CalculateCmifCommand.CanExecute(null));
        if (field == "matrix") { vm.SharedSelections[0].IsSelected = false; vm.MatrixConditionsConfirmed = true; }
        else vm.SharedMinimum = field == "text" ? "bad" : "130";
        Assert.False(vm.CalculateCmifCommand.CanExecute(null)); Assert.Same(result, vm.Cmif); Assert.False(vm.IsDirty);
        Assert.NotEmpty(vm.CmifInputError);
        vm.SharedMinimum = "80"; vm.SharedSelections[0].IsSelected = true; vm.MatrixConditionsConfirmed = true;
        Assert.True(vm.CalculateCmifCommand.CanExecute(null)); vm.DisposeSignals();
    }

    [Fact]
    public async Task CmifDoesNotDependOnPolyreferenceScanSettingsOrSingleReferenceConfirmation()
    {
        var vm = await Calculate(); vm.CommonMethod = vm.CommonMethods[2];
        vm.PolyHighDegree = "bad"; vm.SharedReferenceConfirmed = false;
        Assert.NotEmpty(vm.PolyInputError); Assert.Empty(vm.CmifInputError);
        Assert.False(vm.ScanPolyCommand.CanExecute(null)); Assert.True(vm.CalculateCmifCommand.CanExecute(null));
        vm.MatrixConditionsConfirmed = false; Assert.Contains("确认", vm.CmifInputError);
        Assert.False(vm.CalculateCmifCommand.CanExecute(null)); vm.DisposeSignals();
    }

    [Fact]
    public async Task CmifInvalidBandKeepsExportsAndReopeningRestoresAppliedInput()
    {
        var vm = await Calculate(); Assert.True(await vm.SaveProjectAsync(ProjectPath)); var result = vm.Cmif;
        vm.ExportCmifCommand.Execute(null); var before = Path.Combine(directory, "before.csv"); var after = Path.Combine(directory, "after.csv");
        Assert.True(await vm.ExportResultsAsync(before), vm.ErrorMessage);
        vm.SharedMinimum = "NaN"; Assert.Contains("起始频率", vm.CmifInputError);
        await vm.CalculateCmifAsync(); Assert.Contains(vm.CmifInputError, vm.ErrorMessage);
        Assert.Same(result, vm.Cmif); Assert.False(vm.IsBusy); Assert.False(vm.IsDirty);
        Assert.True(await vm.ExportResultsAsync(after), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(before), await File.ReadAllTextAsync(after));
        Assert.True(await vm.SaveProjectAsync(ProjectPath), vm.ErrorMessage); Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        Assert.Equal("80", vm.SharedMinimum); Assert.Empty(vm.CmifInputError); Assert.True(vm.CalculateCmifCommand.CanExecute(null));
        vm.DisposeSignals();
    }
}
