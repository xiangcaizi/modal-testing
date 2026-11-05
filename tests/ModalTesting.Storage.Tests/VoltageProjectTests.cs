using System.Text.Json.Nodes;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Storage.Projects;

namespace ModalTesting.Storage.Tests;

public sealed class VoltageProjectTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-voltage-store-").FullName;
    private string FilePath => Path.Combine(directory, "voltage.mtproj");
    private readonly ProjectStore store = new();
    private static ModalProject Project()
    {
        var settings = new VoltageCaptureSettings("Dev7", new("Dev7/ai3", InputCoupling.AC), new("Dev7/ai0", InputCoupling.DC), 4096, 256);
        var device = new VoltageDevice("Dev7", "USB-4431", "FIXTURE", false, new[] { "Dev7/ai0", "Dev7/ai1", "Dev7/ai2", "Dev7/ai3" });
        var record = new VoltageRecord(Guid.NewGuid(), DateTimeOffset.UtcNow, new(device, settings, 4096.125),
            Enumerable.Range(0, 256).Select(i => new RawVoltageSample(i * .01, -i * .02)));
        return new(null, null, null, null, null, voltageRecord: record);
    }
    [Fact]
    public async Task VoltageOnlyProjectPreservesActualRateChannelsIdentityAndEverySample()
    {
        var original = Project(); await store.SaveFileAsync(FilePath, original);
        var copy = (await store.ReadFileAsync(FilePath)).VoltageRecord!; var record = original.VoltageRecord!;
        Assert.Equal(record.Id, copy.Id); Assert.Equal(record.CompletedUtc, copy.CompletedUtc);
        Assert.Equal(record.Info.Settings, copy.Info.Settings); Assert.Equal(record.Info.ActualRateHz, copy.Info.ActualRateHz);
        Assert.Equal(record.Info.Device.SerialNumber, copy.Info.Device.SerialNumber); Assert.Equal(record.Info.Device.InputChannels, copy.Info.Device.InputChannels);
        Assert.Equal(record.Samples, copy.Samples); Assert.Equal(record.TimeSeconds(255), copy.TimeSeconds(255));
        var root = JsonNode.Parse(await File.ReadAllTextAsync(FilePath))!;
        Assert.Equal(ProjectStore.FormatVersion, (int)root["version"]!); Assert.Null(root["acquisition"]);
        Assert.Null(root["rawVoltage"]!["settings"]!["channel1"]!["voltsPerUnit"]);
    }
    [Theory]
    [InlineData("actual-rate")] [InlineData("requested-rate")] [InlineData("duplicate-channel")]
    [InlineData("excitation")] [InlineData("range")] [InlineData("count")] [InlineData("empty-device")]
    [InlineData("simulated")] [InlineData("missing-rate")] [InlineData("missing-voltage")]
    [InlineData("null-sample")] [InlineData("old-version")] [InlineData("bad-coupling")]
    public async Task InvalidOrIncompleteHardwareProvenanceIsRejected(string defect)
    {
        await store.SaveFileAsync(FilePath, Project()); var root = JsonNode.Parse(await File.ReadAllTextAsync(FilePath))!;
        var record = root["rawVoltage"]!; var settings = record["settings"]!;
        switch (defect)
        {
            case "actual-rate": record["actualRateHz"] = 0; break;
            case "requested-rate": settings["requestedRateHz"] = -1; break;
            case "duplicate-channel": settings["channel2"]!["physicalChannel"] = "Dev7/ai3"; break;
            case "excitation": settings["channel1"]!["excitationAmps"] = .0021; break;
            case "range": settings["channel1"]!["rangeVolts"] = 5; break;
            case "count": record["samples"]!.AsArray().RemoveAt(0); break;
            case "empty-device": record["device"] = null; break;
            case "simulated": record["device"]!["isSimulated"] = true; break;
            case "missing-rate": record.AsObject().Remove("actualRateHz"); break;
            case "missing-voltage": record["samples"]![0]!.AsObject().Remove("channel2Volts"); break;
            case "null-sample": record["samples"]![0] = null; break;
            case "old-version": root["version"] = 3; break;
            case "bad-coupling": settings["channel1"]!["coupling"] = "Unknown"; break;
        }
        await File.WriteAllTextAsync(FilePath, root.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(FilePath));
    }
    public void Dispose() { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
}
