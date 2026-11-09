using System.Text.Json.Nodes;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Storage.Tests;
public sealed class SignalBandStorageTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "signal-band-store-" + Guid.NewGuid().ToString("N"));
    private SignalRegionGroup Group()
    {
        var region = new SignalRegion(Guid.NewGuid(), "参考", "", new(0, 0, 4096, 1024, 50, SignalWindow.Hann, true, SignalCalibrationSet.Voltage), true);
        return new(region.Id, [region], new(100, 300, region.Id));
    }
    [Fact]
    public async Task CollectionV2RestoresBandAndReferenceAndReadsLegacyV1()
    {
        Directory.CreateDirectory(directory); var path = Path.Combine(directory, "set.mtsignalset"); var group = Group();
        await SignalAnalysisFiles.SaveRegionsAsync(path, Path.Combine(directory, "raw.mtsignal"), new(Guid.NewGuid(), 8192, 4096, SignalCompletion.Stopped, DateTimeOffset.UtcNow, SignalOrigin.Simulation), group);
        var restored = await SignalAnalysisFiles.ReadRegionsAsync(path); Assert.Equal(2, restored.Version); Assert.Equal(group.Band, restored.Group.Band);
        var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!; json["version"] = 1;
        await File.WriteAllTextAsync(path, json.ToJsonString()); await Assert.ThrowsAsync<FormatException>(() => SignalAnalysisFiles.ReadRegionsAsync(path));
        json["group"]!.AsObject().Remove("band"); await File.WriteAllTextAsync(path, json.ToJsonString());
        var old = await SignalAnalysisFiles.ReadRegionsAsync(path); Assert.Equal(1, old.Version); Assert.Null(old.Group.Band);
    }
    [Theory]
    [InlineData("reference")] [InlineData("unchecked")] [InlineData("range")] [InlineData("unknown")]
    public async Task InvalidBandSettingsCannotOverwriteExistingCollection(string defect)
    {
        Directory.CreateDirectory(directory); var path = Path.Combine(directory, "set.mtsignalset"); var group = Group();
        await SignalAnalysisFiles.SaveRegionsAsync(path, Path.Combine(directory, "raw.mtsignal"), new(Guid.NewGuid(), 8192, 4096, SignalCompletion.Stopped, DateTimeOffset.UtcNow, SignalOrigin.Simulation), group);
        var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        switch (defect)
        {
            case "reference": json["group"]!["band"]!["referenceId"] = Guid.NewGuid(); break;
            case "unchecked": json["group"]!["regions"]![0]!["compare"] = false; break;
            case "range": json["group"]!["band"]!["maximumHz"] = 3000; break;
            case "unknown": json["group"]!["band"]!["future"] = true; break;
        }
        var bytes = System.Text.Encoding.UTF8.GetBytes(json.ToJsonString()); await File.WriteAllBytesAsync(path, bytes);
        await Assert.ThrowsAnyAsync<Exception>(() => SignalAnalysisFiles.ReadRegionsAsync(path)); Assert.Equal(bytes, await File.ReadAllBytesAsync(path));
    }
    [Fact]
    public async Task WorkspaceV3RetainsBandAndCanReadV1AndV2WithoutIt()
    {
        var input = new SignalCalibrationInput(SignalSensorKind.Voltage, "1", SignalSensitivityUnit.None, SignalOutputUnit.Volt);
        var draft = new SignalAnalysisDraft(0, "0", "unfinished", "1024", 50, SignalWindow.Hann, true, 0, input, input);
        var record = new SignalRecentRecord(Path.Combine(directory, "raw.mtsignal"), Guid.NewGuid(), 8192, 4096, SignalCompletion.Stopped, DateTimeOffset.UtcNow, SignalOrigin.Simulation, "", draft, Group());
        var state = SignalWorkspace.Empty with { Records = [record], ActiveId = record.Id }; var store = new SignalWorkspaceStore(Path.Combine(directory, "workspace.json"));
        await store.SaveAsync(state); var read = await store.ReadAsync(); Assert.Equal(3, read.Version); Assert.Equal(record.Regions!.Band, read.Records[0].Regions!.Band);
        var before = await File.ReadAllBytesAsync(store.FilePath);
        await Assert.ThrowsAsync<FormatException>(() => store.SaveAsync(state with { Version = 2 })); Assert.Equal(before, await File.ReadAllBytesAsync(store.FilePath));
        foreach (var version in new[] { 1, 2 })
        {
            var old = state with { Version = version, Records = [record with { Regions = version == 1 ? null : record.Regions with { Band = null } }] };
            await store.SaveAsync(old); var restored = await store.ReadAsync(); Assert.Equal(version, restored.Version); Assert.Null(restored.Records[0].Regions?.Band);
            Assert.Equal("unfinished", restored.Records[0].Draft.EndSeconds);
        }
    }
    public void Dispose() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
}
