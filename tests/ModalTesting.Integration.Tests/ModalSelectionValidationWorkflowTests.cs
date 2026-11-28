using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed class ModalSelectionValidationWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-selection-").FullName;
    private string PathOf(string name) => Path.Combine(directory, name);

    [Theory][InlineData(false, "near")][InlineData(true, "near")]
    [InlineData(false, "many")][InlineData(true, "many")]
    public async Task InvalidSingleAndSharedPoleSelectionDisablesReconstruction(bool shared, string selection)
    {
        var vm = new MainWindowViewModel();
        await new ProjectStore().SaveFileAsync(PathOf("input.mtproj"), ModalSelectionFixture.SingleOrShared(shared, selection));
        Assert.True(await vm.OpenProjectAsync(PathOf("input.mtproj")), vm.ErrorMessage);
        var rows = shared ? vm.SharedAdvancedRows : vm.AdvancedRows;
        var command = shared ? vm.ReconstructSharedAdvancedCommand : vm.ReconstructAdvancedCommand;
        var original = shared ? (object)vm.AdvancedSharedModal! : vm.AdvancedModal!;
        var notifications = 0; command.CanExecuteChanged += (_, _) => notifications++;
        Assert.True(command.CanExecute(null));
        foreach (var row in rows) row.Included = true;
        Assert.False(command.CanExecute(null)); Assert.True(notifications > 0); Assert.False(vm.IsDirty);
        var error = shared ? vm.SharedReconstructionError : vm.SingleReconstructionError;
        if (selection == "many") { Assert.Contains("17", error); Assert.Contains("16", error); }
        else { Assert.Contains("100.0001", error); Assert.Contains("模型阶次 4", error); }
        var busy = false; vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.IsBusy) && vm.IsBusy) busy = true; };
        if (shared) await vm.ReconstructSharedAdvancedAsync(); else await vm.ReconstructAdvancedAsync();
        Assert.Contains(error, vm.ErrorMessage); Assert.False(busy);
        Assert.Same(original, shared ? (object)vm.AdvancedSharedModal! : vm.AdvancedModal!);
        foreach (var row in rows.Skip(1)) row.Included = false;
        Assert.True(command.CanExecute(null)); Assert.Empty(shared ? vm.SharedReconstructionError : vm.SingleReconstructionError);
        vm.DisposeSignals();
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task ConflictingMatrixChainSelectionDisablesReconstruction(bool group)
    {
        var vm = new MainWindowViewModel();
        await new ProjectStore().SaveFileAsync(PathOf("input.mtproj"), ModalSelectionFixture.Matrix());
        Assert.True(await vm.OpenProjectAsync(PathOf("input.mtproj")), vm.ErrorMessage);
        var keys = ModalSelectionFixture.MatrixConflictKeys(vm.Polyreference!.Scan, group).ToHashSet();
        var original = vm.Polyreference;
        foreach (var row in vm.PolyCandidates) row.Included = keys.Contains(row.Pole.Key);
        Assert.False(vm.ReconstructPolyCommand.CanExecute(null)); Assert.Contains(group ? "重复组" : "稳定链", vm.PolyReconstructionError);
        Assert.Contains("Hz", vm.PolyReconstructionError); Assert.Contains("次数", vm.PolyReconstructionError);
        var busy = false; vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.IsBusy) && vm.IsBusy) busy = true; };
        await vm.ReconstructPolyreferenceAsync(); Assert.Contains(vm.PolyReconstructionError, vm.ErrorMessage);
        Assert.Same(original, vm.Polyreference); Assert.False(busy); Assert.False(vm.IsDirty);
        vm.PolyCandidates.First(r => r.Included).Included = false;
        Assert.True(vm.ReconstructPolyCommand.CanExecute(null)); Assert.Empty(vm.PolyReconstructionError); vm.DisposeSignals();
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task DistinctCloseModesRemainSelectableAndReconstructSuccessfully(bool shared)
    {
        var vm = new MainWindowViewModel();
        await new ProjectStore().SaveFileAsync(PathOf("close.mtproj"), ModalSelectionFixture.SingleOrShared(shared, "close"));
        Assert.True(await vm.OpenProjectAsync(PathOf("close.mtproj")), vm.ErrorMessage);
        foreach (var row in shared ? vm.SharedAdvancedRows : vm.AdvancedRows) row.Included = true;
        Assert.Empty(shared ? vm.SharedReconstructionError : vm.SingleReconstructionError);
        Assert.True((shared ? vm.ReconstructSharedAdvancedCommand : vm.ReconstructAdvancedCommand).CanExecute(null));
        if (shared) await vm.ReconstructSharedAdvancedAsync(); else await vm.ReconstructAdvancedAsync();
        Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Equal(2, shared ? vm.AdvancedSharedModal!.Scan.Selected.Count : vm.AdvancedModal!.Selected.Count); vm.DisposeSignals();
    }

    [Fact]
    public async Task SameDegreeRepeatedGroupRemainsAllowed()
    {
        var vm = new MainWindowViewModel(); await new ProjectStore().SaveFileAsync(PathOf("group.mtproj"), ModalSelectionFixture.Matrix());
        Assert.True(await vm.OpenProjectAsync(PathOf("group.mtproj")), vm.ErrorMessage);
        var group = vm.Polyreference!.Scan.Groups.Last(g => g.PreviousKey is not null);
        foreach (var row in vm.PolyCandidates) row.Included = group.Members.Contains(row.Pole.Key);
        Assert.Empty(vm.PolyReconstructionError); Assert.True(vm.ReconstructPolyCommand.CanExecute(null));
        await vm.ReconstructPolyreferenceAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Equal(group.Members.Count, vm.PolyModes.Count); vm.DisposeSignals();
    }

    [Fact]
    public void CoreSelectionPreservesDistinctKeySemanticsAndRejectsUnknownKeys()
    {
        var scan = ModalSelectionFixture.SingleOrShared(false, "close").Measurements[0].Data.AdvancedModal!;
        var keys = scan.Poles.Select(p => p.Key).ToArray();
        var selected = AdvancedModalResult.ValidateSelection(scan, [keys[1], keys[0], keys[1]]);
        Assert.Equal(keys, selected.Select(p => p.Key));
        Assert.Throws<ArgumentException>(() => AdvancedModalResult.ValidateSelection(scan, ["unknown"]));
        var matrix = ModalSelectionFixture.Matrix().Polyreference!.Scan; var key = matrix.Poles.First().Key;
        Assert.Throws<ArgumentException>(() => PolyreferenceReconstruction.ValidateSelection(matrix, [key, key]));
    }

    public void Dispose() => Directory.Delete(directory, true);
}

public sealed partial class RealModalWorkflowTests
{
    [Theory][InlineData(SingleModalResultKind.Original)][InlineData(SingleModalResultKind.ComplexRefinement)][InlineData(SingleModalResultKind.RealModal)]
    public async Task EmptySelectionKeepsAllSingleResultsAndExports(SingleModalResultKind kind)
    {
        var vm = await Prepare();
        if (kind == SingleModalResultKind.ComplexRefinement) await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        if (kind == SingleModalResultKind.RealModal) await vm.FitRealModalAsync();
        Assert.True(vm.SelectSingleModalResult(kind)); Assert.True(await vm.SaveProjectAsync(PathOf("saved.mtproj")), vm.ErrorMessage);
        var result = vm.AdvancedModal; Assert.True(await vm.ExportCurrentModalParametersAsync(PathOf("before.csv")), vm.ErrorMessage);
        foreach (var row in vm.AdvancedRows) row.Included = false;
        Assert.False(vm.ReconstructAdvancedCommand.CanExecute(null)); Assert.Contains("0", vm.SingleReconstructionError);
        Assert.Equal(vm.SingleReconstructionError, vm.SingleWorkflowStatus);
        await vm.ReconstructAdvancedAsync(); Assert.Contains(vm.SingleReconstructionError, vm.ErrorMessage);
        Assert.Same(result, vm.AdvancedModal); Assert.False(vm.IsDirty);
        Assert.True(await vm.ExportCurrentModalParametersAsync(PathOf("after.csv")), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(PathOf("before.csv")), await File.ReadAllTextAsync(PathOf("after.csv")));
        Assert.True(await vm.SaveProjectAsync(PathOf("pending.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathOf("pending.mtproj")), vm.ErrorMessage);
        Assert.Empty(vm.SingleReconstructionError); Assert.Equal(kind, vm.AdvancedModal!.CurrentResult); vm.DisposeSignals();
    }
}

public sealed partial class CommonCurrentWorkflowTests
{
    [Theory][InlineData(false, CommonModalResultKind.Original)][InlineData(false, CommonModalResultKind.ComplexRefinement)]
    [InlineData(true, CommonModalResultKind.Original)][InlineData(true, CommonModalResultKind.RealModal)]
    public async Task EmptySelectionKeepsAllCommonResultsAndExports(bool matrix, CommonModalResultKind kind)
    {
        var vm = await Open(matrix); Assert.True(vm.SelectCommonResult(kind)); Assert.True(await vm.SaveProjectAsync(FilePath("saved.mtproj")), vm.ErrorMessage);
        var result = vm.CommonCurrent; Assert.True(vm.PrepareCommonExport()); Assert.True(await vm.ExportResultsAsync(FilePath("before.csv")), vm.ErrorMessage);
        if (matrix) foreach (var row in vm.PolyCandidates) row.Included = false;
        else foreach (var row in vm.SharedAdvancedRows) row.Included = false;
        Assert.False((matrix ? vm.ReconstructPolyCommand : vm.ReconstructSharedAdvancedCommand).CanExecute(null));
        var error = matrix ? vm.PolyReconstructionError : vm.SharedReconstructionError; Assert.Contains("0", error);
        if (matrix) await vm.ReconstructPolyreferenceAsync(); else await vm.ReconstructSharedAdvancedAsync();
        Assert.Contains(error, vm.ErrorMessage); Assert.Same(result, vm.CommonCurrent); Assert.False(vm.IsDirty);
        Assert.True(await vm.ExportResultsAsync(FilePath("after.csv")), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(FilePath("before.csv")), await File.ReadAllTextAsync(FilePath("after.csv")));
        Assert.True(await vm.SaveProjectAsync(FilePath("pending.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(FilePath("pending.mtproj")), vm.ErrorMessage);
        Assert.Empty(matrix ? vm.PolyReconstructionError : vm.SharedReconstructionError); Assert.Equal(kind, vm.SelectedCommonResult.Kind); vm.DisposeSignals();
    }

    [Fact]
    public async Task SharedChainConflictNamesTheSelectedOrders()
    {
        var vm = await Open(false); var pole = vm.AdvancedSharedModal!.Scan.Poles.First(p => p.PreviousIndex is not null);
        var keys = new[] { pole.Key, $"{pole.Order - 2}:{pole.PreviousIndex}" };
        foreach (var row in vm.SharedAdvancedRows) row.Included = keys.Contains(row.Pole.Key);
        Assert.False(vm.ReconstructSharedAdvancedCommand.CanExecute(null)); Assert.Contains("稳定链", vm.SharedReconstructionError);
        Assert.Contains($"模型阶次 {pole.Order}", vm.SharedReconstructionError); Assert.Contains($"模型阶次 {pole.Order - 2}", vm.SharedReconstructionError);
        vm.DisposeSignals();
    }
}
