using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.Storage.Exports;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;
public sealed partial class SharedModalWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("shared-workflow-").FullName;
    private string PathFor(string name) => Path.Combine(directory, name);
    private async Task<MainWindowViewModel> Open(bool spectral = false, bool result = false)
    {
        var items = SharedModalFixture.Create(spectral: spectral);
        await new ProjectStore().SaveFileAsync(PathFor("input.mtproj"), new(items, items[2].Definition.Id, sharedModal: result ? SharedModalFixture.Exact(items, spectral) : null));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(PathFor("input.mtproj")), vm.ErrorMessage);
        vm.SharedSource = vm.MultiSources.Single(s => s.Kind == (spectral ? MultiModeSource.ImpactSpectra : MultiModeSource.ImportedFrf));
        return vm;
    }
    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task CommonFitSaveReopenPlotAndExportsRetainAllPointIdentities(bool spectral)
    {
        var vm = await Open(spectral); Assert.False(vm.CanFitShared); vm.SharedReferenceConfirmed = true;
        Assert.True(vm.CanFitShared); await vm.FitSharedAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Equal(7, vm.SelectedTab); Assert.Equal(2, vm.SharedModes.Count); Assert.Equal(5, vm.SharedShapeRows.Count);
        Assert.NotNull(vm.SharedShapePlot); Assert.NotNull(vm.SharedFitPlot); Assert.NotNull(vm.SharedResidualPlot);
        var result = vm.SharedModal!; vm.SelectedSharedMode = vm.SharedModes[1]; vm.SelectedSharedPoint = vm.SharedPoints[4];
        Assert.InRange(vm.SharedShapeRows[3].RelativeComponent, -1.00001, -.99999);
        Assert.True(await vm.SaveProjectAsync(PathFor("result.mtproj")), vm.ErrorMessage);
        var copy = new MainWindowViewModel(); Assert.True(await copy.OpenProjectAsync(PathFor("result.mtproj")), copy.ErrorMessage);
        Assert.Equal(result.Input.Fingerprint, copy.SharedModal!.Input.Fingerprint); Assert.False(copy.IsDirty);
        Assert.All(copy.CaptureProject().Measurements, m => { Assert.Null(m.Data.Fit); Assert.Null(m.Data.MultiMode); });
        copy.ExportSharedCommand.Execute(null); Assert.Equal(ExportContent.Parameters, copy.SelectedExportContent.Kind); Assert.False(copy.CanChooseExportUnit);
        foreach (var content in copy.ExportContents.ToArray())
        {
            copy.SelectedExportContent = content; Assert.True(await copy.ExportResultsAsync(PathFor(content.Kind + ".csv")), copy.ErrorMessage);
            Assert.False(copy.IsDirty);
        }
        copy.SelectedMeasurement = copy.Measurements[0]; Assert.Same(copy.SharedModal, copy.CaptureProject().SharedModal);
    }
    [Fact]
    public async Task FailedOrCancelledRefitAndBusyEditsPreserveCommittedResult()
    {
        var vm = await Open(result: true); var result = vm.SharedModal; var selected = vm.CurrentMeasurement!.Id;
        vm.SharedSeeds = "bad"; await vm.FitSharedAsync(); Assert.True(vm.HasError); Assert.Same(result, vm.SharedModal); Assert.False(vm.IsDirty);
        vm.SharedSeeds = "120,175"; var running = vm.FitSharedAsync(); Assert.True(vm.IsBusy);
        vm.SelectedSharedMode = vm.SharedModes.Last(); vm.SelectedSharedPoint = vm.SharedPoints.Last();
        Assert.Equal(vm.SharedModes.Last(), vm.SelectedSharedMode); Assert.Equal(vm.SharedPoints.Last(), vm.SelectedSharedPoint);
        Assert.Same(result, vm.SharedModal); Assert.False(vm.PrepareSharedExport());
        vm.SelectedMeasurement = vm.Measurements[0]; vm.SharedSelections[0].IsSelected = false; vm.SharedReferenceConfirmed = false;
        Assert.False(vm.AddMeasurement()); Assert.False(vm.ApplyMeasurement()); Assert.True(vm.SharedSelections[0].IsSelected); Assert.Equal(selected, vm.CurrentMeasurement!.Id);
        vm.CancelSharedModal(); await running; Assert.Same(result, vm.SharedModal); Assert.False(vm.IsDirty); Assert.False(vm.HasError);
    }
    [Fact]
    public async Task UnrelatedMeasurementsAndDraftsPreserveResultButIncludedMetadataInvalidatesIt()
    {
        var vm = await Open(result: true); var result = vm.SharedModal;
        vm.SharedMinimum = "100"; vm.SharedSelections[0].IsSelected = false; Assert.False(vm.SharedReferenceConfirmed);
        Assert.Same(result, vm.SharedModal); Assert.True(vm.AddMeasurement()); vm.MeasurementSetup.Name = "unrelated";
        Assert.True(vm.ApplyMeasurement()); Assert.Same(result, vm.SharedModal);
        vm.SelectedMeasurement = vm.Measurements[1]; Assert.Same(result, vm.SharedModal);
        vm.MeasurementSetup.ResponseDirection = MeasurementDirection.NegativeZ; Assert.Same(result, vm.SharedModal);
        Assert.True(vm.ApplyMeasurement()); Assert.Null(vm.SharedModal); Assert.Null(vm.SharedShapePlot); Assert.Empty(vm.SharedModes);
        Assert.DoesNotContain(vm.ExportSources, s => s.Kind == ExportSource.SharedModes); Assert.Null(vm.CaptureProject().SharedModal);
    }
    [Fact]
    public async Task ChangedImpactReviewInvalidatesSharedH1AndNewProjectClearsSelections()
    {
        var vm = await Open(spectral: true, result: true); Assert.NotNull(vm.SharedModal);
        vm.ResetImpactReviewCommand.Execute(null); Assert.Null(vm.Spectra); Assert.Null(vm.SharedModal);
        vm.NewProject(); Assert.Empty(vm.SharedSelections); Assert.Null(vm.SharedShapePlot); Assert.False(vm.SharedReferenceConfirmed);
    }
    [Fact]
    public async Task IndependentFitAndAddingAnotherImportedFrfPreserveSharedInputs()
    {
        var vm = await Open(result: true); var result = vm.SharedModal;
        vm.AnalysisMethod = vm.AnalysisMethods[1]; vm.AnalysisMinimum = "95"; vm.AnalysisMaximum = "205"; vm.AnalysisSeeds = "120,175";
        await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage); Assert.Same(result, vm.SharedModal);
        await vm.ImportAsync(await MultiPointFixture.WriteAsync(directory, 0), _ => null);
        Assert.False(vm.HasError, vm.ErrorMessage); Assert.Equal(6, vm.Measurements.Count); Assert.Same(result, vm.SharedModal);
        Assert.True(vm.CaptureProject().SharedModal!.Input.Matches(vm.CaptureProject().Measurements));
    }
    public void Dispose() => Directory.Delete(directory, true);
}
