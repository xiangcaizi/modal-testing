using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class CommonCurrentWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task ClearingCommonResultKeepsScanDraftAndSelectedInputs(bool matrix)
    {
        var vm = await Open(matrix); SetResetDraft(vm, matrix);
        var ids = vm.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).Order().ToArray();
        (matrix ? vm.ClearPolyCommand : vm.ClearSharedAdvancedCommand).Execute(null);
        Assert.False(vm.HasCommonCurrent); Assert.Empty(vm.CommonModes);
        Assert.Equal(matrix ? 2 : 1, vm.CommonMethod.Id);
        AssertResetDraft(vm, matrix, ids);
        Assert.DoesNotContain(vm.ExportSources, s => s.Kind == (matrix ? ExportSource.PolyreferenceModes : ExportSource.AdvancedSharedModes));
        Assert.True(await vm.SaveProjectAsync(FilePath("cleared.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(FilePath("cleared.mtproj")), vm.ErrorMessage);
        Assert.False(vm.HasCommonCurrent); Assert.Null(matrix ? (object?)vm.Polyreference : vm.AdvancedSharedModal);
        vm.DisposeSignals();
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task InvalidatingCommonResultKeepsItsEditableScanDraft(bool matrix)
    {
        var vm = await Open(matrix); SetResetDraft(vm, matrix);
        var ids = vm.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).Order().ToArray();
        vm.MeasurementSetup.Name += " edited"; Assert.True(vm.ApplyMeasurement(), vm.ErrorMessage);
        Assert.False(vm.HasCommonCurrent); AssertResetDraft(vm, matrix, ids);
        Assert.False(matrix ? vm.MatrixConditionsConfirmed : vm.SharedReferenceConfirmed);
        vm.DisposeSignals();
    }

    [Theory]
    [InlineData(1, CommonModalResultKind.Original)][InlineData(1, CommonModalResultKind.RealModal)]
    [InlineData(2, CommonModalResultKind.Original)][InlineData(2, CommonModalResultKind.ComplexRefinement)]
    public async Task InvalidatingInactiveMethodPreservesBothMethodsInputDrafts(int affectedMethod, CommonModalResultKind kind)
    {
        var vm = await OpenCombinedMethods(); vm.CommonMethod = vm.CommonMethods[affectedMethod];
        var affectedId = vm.SharedSelections.First(s => s.IsSelected).Id;
        vm.SharedMinimum = "inactive draft";
        vm.CommonMethod = vm.CommonMethods[affectedMethod == 1 ? 2 : 1];
        Assert.True(vm.SelectCommonResult(kind));
        var matrix = vm.UsePolyreference; var unaffected = vm.CommonCurrent!;
        Assert.True(vm.PrepareCommonExport()); Assert.True(await vm.ExportResultsAsync(FilePath("before.csv")), vm.ErrorMessage);
        SetResetDraft(vm, matrix);
        vm.SharedReferenceConfirmed = true; vm.MatrixConditionsConfirmed = true;
        var ids = vm.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).Order().ToArray();
        vm.SelectedMeasurement = vm.Measurements.Single(m => m.Id == affectedId);
        vm.MeasurementSetup.Name += " edited"; Assert.True(vm.ApplyMeasurement(), vm.ErrorMessage);
        Assert.Equal(unaffected.Modes, vm.CommonModes); AssertResetDraft(vm, matrix, ids);
        Assert.True(matrix ? vm.MatrixConditionsConfirmed : vm.SharedReferenceConfirmed);
        Assert.Equal(kind, vm.CommonCurrent!.Kind);
        Assert.True(vm.PrepareCommonExport()); Assert.True(await vm.ExportResultsAsync(FilePath("after.csv")), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(FilePath("before.csv")), await File.ReadAllTextAsync(FilePath("after.csv")));
        vm.CommonMethod = vm.CommonMethods[affectedMethod];
        Assert.False(vm.HasCommonCurrent); Assert.Equal("inactive draft", vm.SharedMinimum);
        Assert.False(affectedMethod == 1 ? vm.SharedReferenceConfirmed : vm.MatrixConditionsConfirmed);
        vm.CommonMethod = vm.CommonMethods[affectedMethod == 1 ? 2 : 1];
        Assert.True(await vm.SaveProjectAsync(FilePath("unaffected.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(FilePath("unaffected.mtproj")), vm.ErrorMessage);
        Assert.Equal(kind, vm.CommonCurrent!.Kind); Assert.Equal(unaffected.Modes, vm.CommonModes);
        Assert.True(vm.PrepareCommonExport()); Assert.True(await vm.ExportResultsAsync(FilePath("reopened.csv")), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(FilePath("before.csv")), await File.ReadAllTextAsync(FilePath("reopened.csv")));
        vm.DisposeSignals();
    }

    [Fact]
    public async Task NewProjectResetsSharedScanOrdersInsteadOfInheritingThePreviousDraft()
    {
        var vm = await Open(false); vm.SharedLowOrder = "12"; vm.SharedHighOrder = "unfinished";
        vm.NewProject(); Assert.Equal("4", vm.SharedLowOrder); Assert.Equal("24", vm.SharedHighOrder);
        Assert.Equal("1", vm.SharedFrequencyTolerance); Assert.Equal("10", vm.SharedDampingTolerance);
        vm.DisposeSignals();
    }

    [Fact]
    public async Task UnvisitedSharedMethodKeepsItsAppliedInputsWhenItsResultIsInvalidated()
    {
        var vm = await OpenCombinedMethods(); Assert.True(vm.UsePolyreference);
        var input = vm.AdvancedSharedModal!.Input;
        vm.SelectedMeasurement = vm.Measurements.Single(m => m.Id == input.Channels[0].Definition.Id);
        vm.MeasurementSetup.Name += " changed"; Assert.True(vm.ApplyMeasurement(), vm.ErrorMessage);
        vm.CommonMethod = vm.CommonMethods[1];
        Assert.Null(vm.AdvancedSharedModal); Assert.Equal("40", vm.SharedMinimum); Assert.Equal("300", vm.SharedMaximum);
        Assert.Equal(input.Channels.Select(c => c.Definition.Id).Order(), vm.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).Order());
        Assert.False(vm.SharedReferenceConfirmed); vm.DisposeSignals();
    }

    [Fact]
    public async Task InvalidatingLocalFitKeepsTheOtherMethodsReferenceConfirmationAndResult()
    {
        var local = SharedModalFixture.Create(spectral: true); var shared = SharedProject.Value;
        var path = FilePath("local-invalidated.mtproj");
        await new ProjectStore().SaveFileAsync(path, new(local.Concat(shared.Measurements), local[0].Definition.Id,
            sharedModal: SharedModalFixture.Exact(local, spectral: true), advancedSharedModal: shared.AdvancedSharedModal));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
        vm.CommonMethod = vm.CommonMethods[0]; vm.SharedMinimum = "local draft";
        vm.CommonMethod = vm.CommonMethods[1]; var current = vm.AdvancedSharedModal;
        Assert.True(vm.SharedReferenceConfirmed);
        vm.MeasurementSetup.Name += " changed"; Assert.True(vm.ApplyMeasurement(), vm.ErrorMessage);
        Assert.Null(vm.SharedModal); Assert.Same(current, vm.AdvancedSharedModal); Assert.True(vm.SharedReferenceConfirmed);
        vm.CommonMethod = vm.CommonMethods[0]; Assert.Equal("local draft", vm.SharedMinimum); Assert.False(vm.SharedReferenceConfirmed);
        vm.DisposeSignals();
    }

    private static void SetResetDraft(MainWindowViewModel vm, bool matrix)
    {
        vm.SharedMinimum = "unfinished"; vm.SharedMaximum = "299";
        vm.SharedSelections.First(s => s.IsSelected).IsSelected = false;
        if (matrix) { vm.PolyHighDegree = "degree draft"; vm.PolyFrequencyTolerance = "2.5"; vm.PolyDampingTolerance = "17"; }
        else { vm.SharedHighOrder = "order draft"; vm.SharedFrequencyTolerance = "2.5"; vm.SharedDampingTolerance = "17";
            vm.SharedStableTransitions = "3"; vm.SharedMinimumMac = "0.9"; vm.SharedMaximumOrderError = "12"; }
    }
    private static void AssertResetDraft(MainWindowViewModel vm, bool matrix, Guid[] ids)
    {
        Assert.Equal("unfinished", vm.SharedMinimum); Assert.Equal("299", vm.SharedMaximum);
        Assert.Equal(ids, vm.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).Order());
        Assert.Equal("2.5", matrix ? vm.PolyFrequencyTolerance : vm.SharedFrequencyTolerance);
        Assert.Equal("17", matrix ? vm.PolyDampingTolerance : vm.SharedDampingTolerance);
        Assert.Equal(matrix ? "degree draft" : "order draft", matrix ? vm.PolyHighDegree : vm.SharedHighOrder);
        if (!matrix) { Assert.Equal("3", vm.SharedStableTransitions); Assert.Equal("0.9", vm.SharedMinimumMac); Assert.Equal("12", vm.SharedMaximumOrderError); }
    }
}
