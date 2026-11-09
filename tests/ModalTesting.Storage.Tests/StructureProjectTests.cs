using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Storage.Tests;
public sealed class StructureProjectTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("structure-store-").FullName;
    private string PathName => Path.Combine(directory, "structure.mtproj");
    private readonly ProjectStore store = new();
    private static ModalProject Project()
    {
        var items = SharedModalFixture.Create();
        return new(items, items[2].Definition.Id, sharedModal: SharedModalFixture.Exact(items),
            structure: new(Enumerable.Range(0, 4).Select(i => new StructureEdge(items[i].Definition.Id, items[i + 1].Definition.Id))));
    }
    [Fact]
    public async Task GeometryRoundTripKeepsIdsAndExactModalFrames()
    {
        var p = Project(); await store.SaveFileAsync(PathName, p); var copy = await store.ReadFileAsync(PathName);
        Assert.Equal(p.Structure.Edges, copy.Structure.Edges); Assert.Equal(p.SharedModal!.Input.Fingerprint, copy.SharedModal!.Input.Fingerprint);
        var a = new StructureModeScene(p.Structure, p.Measurements, p.SharedModal, 2);
        var b = new StructureModeScene(copy.Structure, copy.Measurements, copy.SharedModal, 2);
        foreach (var phase in new[] { 0, 90, 180, 270 }) Assert.Equal(a.Frame(phase, .15), b.Frame(phase, .15));
        var json = JsonNode.Parse(await File.ReadAllTextAsync(PathName))!; Assert.Equal(ProjectStore.FormatVersion, (int)json["version"]!);
        Assert.Equal(StructureGeometry.Format, (string)json["structure"]!["format"]!);
    }
    [Theory] [InlineData("orphan")] [InlineData("self")] [InlineData("duplicate")] [InlineData("reverse")]
    [InlineData("format")] [InlineData("null-edges")] [InlineData("unknown-field")] [InlineData("version9")]
    public async Task InvalidOrUnsupportedGeometryIsRejected(string defect)
    {
        await store.SaveFileAsync(PathName, Project()); var json = JsonNode.Parse(await File.ReadAllTextAsync(PathName))!;
        var s = json["structure"]!; var edges = s["edges"]!.AsArray();
        switch (defect)
        {
            case "orphan": edges[0]!["start"] = Guid.NewGuid(); break;
            case "self": edges[0]!["end"] = edges[0]!["start"]!.DeepClone(); break;
            case "duplicate": edges.Add(edges[0]!.DeepClone()); break;
            case "reverse": edges.Add(new JsonObject { ["start"] = edges[0]!["end"]!.DeepClone(), ["end"] = edges[0]!["start"]!.DeepClone() }); break;
            case "format": s["format"] = "guess-connections"; break;
            case "null-edges": s["edges"] = null; break;
            case "unknown-field": s["fixedNodes"] = new JsonArray(); break;
            case "version9": json["version"] = 9; break;
        }
        await File.WriteAllTextAsync(PathName, json.ToJsonString()); await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(PathName));
    }
    [Fact]
    public async Task VersionNineHasNoInventedEdgesAndGeometryCanExistWithoutModalResult()
    {
        await store.SaveFileAsync(PathName, Project()); var json = JsonNode.Parse(await File.ReadAllTextAsync(PathName))!;
        json["version"] = 9; json.AsObject().Remove("structure"); await File.WriteAllTextAsync(PathName, json.ToJsonString());
        var old = await store.ReadFileAsync(PathName); Assert.Empty(old.Structure.Edges); Assert.NotNull(old.SharedModal);
        var p = Project(); await store.SaveFileAsync(PathName, new(p.Measurements, p.SelectedMeasurementId, structure: p.Structure));
        var copy = await store.ReadFileAsync(PathName); Assert.Equal(4, copy.Structure.Edges.Count); Assert.Null(copy.SharedModal);
    }
    public void Dispose() => Directory.Delete(directory, true);
}
