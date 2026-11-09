using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
namespace ModalTesting.Storage.Tests;
public sealed class SensorCatalogStorageTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("sensor-catalog-").FullName;
    private string PathFor(string name) => Path.Combine(directory, name);
    private static ModalProject Project()
    {
        var empty = new ModalProject(null, null, null, null, null); var setup = SignalFixture.Setup();
        var unbound = setup.Channels[1].Sensor! with { ComponentId = Guid.NewGuid(), Component = "备用轴" };
        return new(empty.Measurements, empty.SelectedMeasurementId, signalSetup: setup,
            signalSensors: SignalSensorCatalog.FromSetup(setup).Merge([unbound]));
    }
    [Fact] public async Task SaveAndSaveAsKeepUnboundComponentsAndCurrentBindings()
    {
        var store = new ProjectStore(); var source = Project(); var path = PathFor("sensors.mtproj");
        await store.SaveFileAsync(path, source); var read = await store.ReadFileAsync(path);
        Assert.Equal(source.SignalSensors.Components, read.SignalSensors.Components);
        var copy = PathFor("copy.mtproj"); await store.SaveFileAsync(copy, ProjectStore.WithSignals(read, null));
        Assert.Equal(source.SignalSensors.Components, (await store.ReadFileAsync(copy)).SignalSensors.Components);
    }
    [Fact] public async Task Version13MigratesOnlyKnownBoundSensors()
    {
        var store = new ProjectStore(); var path = PathFor("old.mtproj"); await store.SaveFileAsync(path, Project());
        var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!; json["version"] = 13; json.AsObject().Remove("signalSensors");
        await File.WriteAllTextAsync(path, json.ToJsonString()); var read = await store.ReadFileAsync(path);
        Assert.Equal(read.SignalSetup!.Channels.Select(c => c.Sensor), read.SignalSensors.Components);
    }
    [Fact] public async Task LegacyRepeatedAxisLabelsRetainDistinctComponentIdentities()
    {
        var store = new ProjectStore(); var path = PathFor("legacy-labels.mtproj"); var source = Project();
        var sensor = source.SignalSetup!.Channels[0].Sensor!;
        var setup = new SignalSetup(source.SignalSetup.Id, 2, source.SignalSetup.Channels.Select((c, i) =>
            c with { Sensor = i == 0 ? sensor : sensor with { ComponentId = Guid.NewGuid() } }).ToArray());
        await store.SaveFileAsync(path, new ModalProject(source.Measurements, source.SelectedMeasurementId, signalSetup: setup));
        var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!; json["version"] = 13; json.AsObject().Remove("signalSensors");
        await File.WriteAllTextAsync(path, json.ToJsonString()); var read = await store.ReadFileAsync(path);
        Assert.Equal(setup.Channels, read.SignalSetup!.Channels);
        Assert.Equal(2, read.SignalSensors.Components.Select(c => c.ComponentId).Distinct().Count());
    }
    [Theory] [InlineData("old-version")] [InlineData("missing")] [InlineData("mismatch")] [InlineData("duplicate")] [InlineData("identity")]
    public async Task CorruptOrDowngradedCatalogCannotBeLoaded(string defect)
    {
        var store = new ProjectStore(); var path = PathFor("bad.mtproj"); await store.SaveFileAsync(path, Project());
        var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!; var components = json["signalSensors"]!["components"]!.AsArray();
        switch(defect)
        {
            case "old-version": json["version"] = 13; break;
            case "missing": json.AsObject().Remove("signalSensors"); break;
            case "mismatch": components[0]!["calibrationRevision"] = 42; break;
            case "duplicate": components.Add(components[0]!.DeepClone()); break;
            case "identity": components[2]!["name"] = "冲突名称"; break;
        }
        await File.WriteAllTextAsync(path, json.ToJsonString()); await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(path));
    }
    public void Dispose() => Directory.Delete(directory, true);
}
