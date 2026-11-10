using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;
public sealed class StructureWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("structure-flow-").FullName;
    private string PathFor(string name) => Path.Combine(directory, name);
    private async Task<MainWindowViewModel> Open()
    {
        var items = SharedModalFixture.Create(); await new ProjectStore().SaveFileAsync(PathFor("input.mtproj"), new(items, items[0].Definition.Id, sharedModal: SharedModalFixture.Exact(items)));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(PathFor("input.mtproj")), vm.ErrorMessage); return vm;
    }
    private static void Chain(MainWindowViewModel vm)
    {
        for (var i = 0; i < 4; i++)
        { vm.StructureStart = vm.StructurePoints[i]; vm.StructureEnd = vm.StructurePoints[i + 1]; Assert.True(vm.AddStructureEdge(), vm.ErrorMessage); }
    }
    [Fact]
    public async Task EditGeometryPreservesCommonFitAndSaveRestoresPausedDisplay()
    {
        var vm = await Open(); var result = vm.SharedModal; Chain(vm);
        Assert.Equal(4, vm.Structure.Edges.Count); Assert.Same(result, vm.SharedModal); Assert.NotNull(vm.StructureScene); Assert.NotNull(vm.StructurePlot);
        vm.SelectedSharedMode = vm.SharedModes[1]; Assert.Equal(2, vm.StructureScene!.ModeNumber);
        Assert.True(await vm.SaveProjectAsync(PathFor("structure.mtproj")), vm.ErrorMessage); Assert.False(vm.IsDirty);
        vm.StructurePhase = 180; vm.StructureAmplitude = 30; vm.StructureSpeed = 1.5; vm.StructureView = vm.StructureViews[2];
        Assert.False(vm.IsDirty); Assert.Same(result, vm.SharedModal);
        var copy = new MainWindowViewModel(); Assert.True(await copy.OpenProjectAsync(PathFor("structure.mtproj")), copy.ErrorMessage);
        Assert.Equal(vm.SelectedTab, copy.SelectedTab); Assert.Equal(vm.Structure.Edges, copy.Structure.Edges); Assert.Equal(0, copy.StructurePhase); Assert.False(copy.StructurePlaying);
        Assert.Equal(15, copy.StructureAmplitude); Assert.False(copy.IsDirty); Assert.NotNull(copy.StructureScene);
        copy.RemoveStructureEdgeCommand.Execute(null); Assert.Equal(3, copy.Structure.Edges.Count); Assert.NotNull(copy.SharedModal);
        copy.ClearStructureCommand.Execute(null); Assert.Empty(copy.Structure.Edges); Assert.Null(copy.StructurePlot); Assert.NotNull(copy.SharedModal);
    }
    [Fact]
    public async Task RejectedEdgesAndIncompleteCoordinateEditsPreserveSavedState()
    {
        var vm = await Open(); Chain(vm); Assert.True(await vm.SaveProjectAsync(PathFor("saved.mtproj")));
        var previous = vm.CurrentMeasurement; var result = vm.SharedModal;
        vm.StructureStart = vm.StructurePoints[1]; vm.StructureEnd = vm.StructurePoints[0]; Assert.False(vm.AddStructureEdge());
        Assert.Equal(4, vm.Structure.Edges.Count); Assert.False(vm.IsDirty);
        vm.MeasurementSetup.ResponseX = vm.MeasurementSetup.ResponseY = vm.MeasurementSetup.ResponseZ = "";
        Assert.False(vm.ApplyMeasurement()); Assert.Same(previous, vm.CurrentMeasurement); Assert.Same(result, vm.SharedModal); Assert.False(vm.IsDirty);
        vm.MeasurementSetup.ResponseX = ".25"; vm.MeasurementSetup.ResponseY = vm.MeasurementSetup.ResponseZ = "0";
        Assert.True(vm.ApplyMeasurement()); Assert.Null(vm.SharedModal); Assert.Null(vm.StructureScene); Assert.NotNull(vm.StructurePlot); Assert.Equal(4, vm.Structure.Edges.Count);
        Assert.Null(vm.CaptureProject().SharedModal);
    }
    [Fact]
    public async Task MissingEndpointResultsShowOnlyOriginalAndNewProjectClearsGeometry()
    {
        var vm = await Open(); Chain(vm); Assert.True(vm.AddMeasurement());
        vm.MeasurementSetup.ResponsePoint = "P6"; vm.MeasurementSetup.ResponseX = "1.2"; vm.MeasurementSetup.ResponseY = vm.MeasurementSetup.ResponseZ = "0";
        vm.MeasurementSetup.ResponseDirection = MeasurementDirection.PositiveZ; Assert.True(vm.ApplyMeasurement());
        vm.StructureStart = vm.StructurePoints[4]; vm.StructureEnd = vm.StructurePoints[5]; Assert.True(vm.AddStructureEdge());
        Assert.NotNull(vm.SharedModal); Assert.Null(vm.StructureScene); Assert.Contains("未参与", vm.StructureNotice); Assert.NotNull(vm.StructurePlot);
        Assert.All(vm.StructurePlot!.Series.OfType<OxyPlot.Series.LineSeries>(), s => Assert.Equal(OxyPlot.LineStyle.Dash, s.LineStyle));
        vm.NewProject(); Assert.Empty(vm.Structure.Edges); Assert.Null(vm.StructurePlot); Assert.False(vm.StructurePlaying);
    }
    [Fact]
    public async Task FailedOpenPreservesGeometryAndIndependentFitsDoNotRewriteConnections()
    {
        var vm = await Open(); Chain(vm); var geometry = vm.Structure;
        await vm.OpenProjectAsync(PathFor("missing.mtproj")); Assert.Same(geometry, vm.Structure); Assert.NotNull(vm.StructureScene);
        vm.AnalysisMethod = vm.AnalysisMethods[1]; vm.AnalysisMinimum = "95"; vm.AnalysisMaximum = "205"; vm.AnalysisSeeds = "120,175";
        var work = vm.RunAnalysisAsync(); Assert.True(vm.IsBusy); Assert.False(vm.AddStructureEdge()); await work;
        Assert.False(vm.HasError, vm.ErrorMessage); Assert.Same(geometry, vm.Structure); Assert.NotNull(vm.StructureScene);
    }
    public void Dispose() => Directory.Delete(directory, true);
}
