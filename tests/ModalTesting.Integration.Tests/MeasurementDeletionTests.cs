using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed class MeasurementDeletionTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("measurement-delete-").FullName;
    private string PathFor(string name) => Path.Combine(directory, name);

    [Fact]
    public async Task CancelPreservesSavedStateAndDeletingNewItemRestoresOtherDataAndDrafts()
    {
        var vm = new MainWindowViewModel();
        var source = await MultiPointFixture.WriteAsync(directory, 0);
        await vm.ImportAsync(source, _ => null); var first = vm.CurrentMeasurement!; var data = vm.Data;
        vm.MeasurementSetup.Name = "尚未应用的名称"; vm.AnalysisMinimum = "101";
        Assert.True(vm.AddMeasurement()); var added = vm.CurrentMeasurement!.Id;
        Assert.True(await vm.SaveProjectAsync(PathFor("cancel.mtproj")), vm.ErrorMessage);
        Assert.False(vm.DeleteCurrentMeasurement(message => { Assert.Contains("测量 2", message); return false; }));
        Assert.False(vm.IsDirty); Assert.Equal(added, vm.CurrentMeasurement!.Id); Assert.Equal(2, vm.Measurements.Count);
        Assert.True(vm.DeleteCurrentMeasurement(_ => true));
        Assert.Single(vm.Measurements); Assert.Equal(first.Id, vm.CurrentMeasurement!.Id); Assert.Same(data, vm.Data);
        Assert.Equal("尚未应用的名称", vm.MeasurementSetup.Name); Assert.Equal("101", vm.AnalysisMinimum);
        Assert.True(vm.IsDirty); Assert.True(File.Exists(source));
        Assert.True(await vm.SaveProjectAsync(PathFor("deleted.mtproj")), vm.ErrorMessage);
        var reopened = await new ProjectStore().ReadFileAsync(PathFor("deleted.mtproj"));
        Assert.Single(reopened.Measurements); Assert.Equal(first.Id, reopened.SelectedMeasurement.Definition.Id);
        Assert.Equal(first.Name, reopened.SelectedMeasurement.Definition.Name);
        Assert.Equal(data!.Samples, reopened.Frf!.Samples);
    }

    [Fact]
    public async Task LastItemDeletionClearsItsResultsAndCreatesFreshUsableItem()
    {
        var vm = new MainWindowViewModel();
        await vm.CaptureFixtureAsync(false); vm.AcceptImpactCommand.Execute(null); await vm.ComputeSpectraAsync();
        Assert.NotNull(vm.Spectra); var previous = vm.CaptureProject();
        Assert.True(vm.DeleteCurrentMeasurement(message => { Assert.Contains("最后一个", message); return true; }));
        Assert.Single(vm.Measurements); Assert.NotEqual(previous.SelectedMeasurementId, vm.CurrentMeasurement!.Id);
        Assert.Empty(vm.ImpactRows); Assert.Null(vm.Spectra); Assert.Null(vm.Data); Assert.Null(vm.CurrentSignalTransfer);
        Assert.False(vm.HasLegacyImpactRecords); Assert.Equal(0, vm.SelectedTab); Assert.True(vm.CanDeleteMeasurement);
        Assert.NotEmpty(previous.Acquisition!.Entries);
        Assert.True(await vm.SaveProjectAsync(PathFor("empty.mtproj")), vm.ErrorMessage);
        Assert.True(vm.AddMeasurement()); Assert.Equal(2, vm.Measurements.Count);
    }

    private async Task<MainWindowViewModel> ConnectedProject()
    {
        var items = SharedModalFixture.Create();
        var edges = Enumerable.Range(0, 4).Select(i => new StructureEdge(items[i].Definition.Id, items[i+1].Definition.Id));
        await new ProjectStore().SaveFileAsync(PathFor("connected.mtproj"),
            new(items, items[2].Definition.Id, sharedModal: SharedModalFixture.Exact(items), structure: new(edges)));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(PathFor("connected.mtproj")), vm.ErrorMessage);
        return vm;
    }

    [Fact]
    public async Task DeletingParticipatingPointRemovesOnlyItsEdgesAndInvalidatesSharedFit()
    {
        var vm = await ConnectedProject(); var before = vm.CaptureProject(); var removed = vm.CurrentMeasurement!.Id;
        Assert.True(vm.DeleteCurrentMeasurement(message => { Assert.Contains("2 条", message); Assert.Contains("重新拟合", message); return true; }));
        Assert.Equal(before.Measurements[3].Definition.Id, vm.CurrentMeasurement!.Id);
        Assert.Null(vm.SharedModal); Assert.Null(vm.StructureScene); Assert.False(vm.StructurePlaying);
        Assert.False(vm.SharedReferenceConfirmed); Assert.Equal(2, vm.Structure.Edges.Count);
        Assert.DoesNotContain(vm.Structure.Edges, e => e.Start == removed || e.End == removed);
        Assert.DoesNotContain(vm.SharedSelections, p => p.Id == removed);
        var after = vm.CaptureProject();
        Assert.Equal(before.Measurements.Where(m => m.Definition.Id != removed).Select(m => m.Data.Frf), after.Measurements.Select(m => m.Data.Frf));
        Assert.True(await vm.SaveProjectAsync(PathFor("connected-deleted.mtproj")), vm.ErrorMessage);
        var copy = new MainWindowViewModel(); Assert.True(await copy.OpenProjectAsync(PathFor("connected-deleted.mtproj")), copy.ErrorMessage);
        Assert.Equal(4, copy.Measurements.Count); Assert.Equal(vm.Structure.Edges, copy.Structure.Edges); Assert.Null(copy.SharedModal);
        Assert.Equal(vm.CurrentMeasurement.Id, copy.CurrentMeasurement!.Id); Assert.NotNull(before.SharedModal);
    }

    [Fact]
    public async Task DeletingUnrelatedItemPreservesSharedFitAndGeometry()
    {
        var vm = await ConnectedProject(); var shared = vm.SharedModal; var edges = vm.Structure.Edges.ToArray();
        Assert.True(vm.AddMeasurement());
        Assert.True(vm.DeleteCurrentMeasurement(message => { Assert.DoesNotContain("重新拟合", message); return true; }));
        Assert.Same(shared, vm.SharedModal); Assert.Equal(edges, vm.Structure.Edges); Assert.NotNull(vm.StructureScene);
        Assert.True(await vm.SaveProjectAsync(PathFor("unrelated.mtproj")), vm.ErrorMessage);
    }

    [Fact]
    public void StaleConfirmationCannotDeleteADifferentSelection()
    {
        var vm = new MainWindowViewModel(); var first = vm.CurrentMeasurement!.Id; vm.AddMeasurement();
        Assert.False(vm.DeleteCurrentMeasurement(_ => { vm.SelectedMeasurement = vm.Measurements[0]; return true; }));
        Assert.Equal(2, vm.Measurements.Count); Assert.Equal(first, vm.CurrentMeasurement!.Id);
    }

    public void Dispose() => Directory.Delete(directory, true);
}
