using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Projects;

namespace ModalTesting.Storage.Tests;

public sealed class SingleNavigationStorageTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("single-navigation-storage-").FullName;
    [Fact]
    public async Task NavigationRoundTripsAndVersion41CannotCarryIt()
    {
        var item = new Measurement(MeasurementDefinition.Unspecified(), new());
        var state = new ProjectWorkbenchState(true, 2, 0, null, [], [], singleAnalysis: [new(item.Definition.Id, MultiModeSource.ImpactSpectra, 1)]);
        var project = new ModalProject([item], item.Definition.Id, workbench: state);
        var path = Path.Combine(directory, "nav.mtproj"); var store = new ProjectStore(); await store.SaveFileAsync(path, project);
        Assert.Equal(state.SingleAnalysis, (await store.ReadFileAsync(path)).Workbench!.SingleAnalysis);
        var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        Assert.Equal(ProjectStore.FormatVersion, json["version"]!.GetValue<int>());
        json["version"] = 41; await File.WriteAllTextAsync(path, json.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(path));
        json["workbench"]!["singleAnalysis"] = null; await File.WriteAllTextAsync(path, json.ToJsonString());
        Assert.Empty((await store.ReadFileAsync(path)).Workbench!.SingleAnalysis);
    }
    [Fact]
    public void InvalidDuplicateAndForeignNavigationIsRejected()
    {
        var item = new Measurement(MeasurementDefinition.Unspecified(), new()); var id = item.Definition.Id;
        ProjectWorkbenchState State(params SingleAnalysisNavigation[] navigation) => new(true, 2, 0, null, [], [], singleAnalysis: navigation);
        Assert.Throws<ArgumentException>(() => State(new SingleAnalysisNavigation(Guid.Empty, MultiModeSource.ImportedFrf, 0)));
        Assert.Throws<ArgumentException>(() => State(new SingleAnalysisNavigation(id, (MultiModeSource)19, 0)));
        Assert.Throws<ArgumentException>(() => State(new SingleAnalysisNavigation(id, MultiModeSource.ImportedFrf, 3)));
        Assert.Throws<ArgumentException>(() => State(new(id, MultiModeSource.ImportedFrf, 0), new(id, MultiModeSource.ImportedFrf, 1)));
        Assert.Throws<ArgumentException>(() => new ModalProject([item], id, workbench: State(new SingleAnalysisNavigation(Guid.NewGuid(), MultiModeSource.ImportedFrf, 0))));
    }
    public void Dispose() { Directory.Delete(directory, recursive: true); }
}
