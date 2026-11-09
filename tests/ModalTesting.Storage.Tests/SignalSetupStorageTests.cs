using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Projects;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Storage.Tests;

public sealed class SignalSetupStorageTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("signal-setup-").FullName;
    private string PathFor(string name) => Path.Combine(directory, name);
    public void Dispose() => Directory.Delete(directory, true);
    private async Task<string> Write(bool configured = true)
    {
        var path = PathFor("record.mtsignal"); var header = SignalFixture.Header();
        await using var writer = await SignalFileWriter.CreateAsync(path, configured ? header.WithSetup(SignalFixture.Setup()) : header);
        await writer.AppendAsync(SignalFixture.Block(0)); await writer.CompleteAsync(new(1024, DateTimeOffset.UtcNow, SignalCompletion.Stopped, ""));
        return path;
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task BothRecordingVersionsPreserveRawSamplesAndExplicitCalibrationDefaults(bool configured)
    {
        var path = await Write(configured); var bytes = await File.ReadAllBytesAsync(path);
        Assert.Equal(configured ? "MTSIG002" : "MTSIG001", Encoding.ASCII.GetString(bytes, 0, 8));
        using var reader = await SignalFileReader.OpenAsync(path);
        Assert.Equal(Enumerable.Range(0, 1024).Select(i => (double)i), await reader.ReadChannelAsync(0, 0, 1024));
        Assert.Equal(configured ? SignalSensorKind.Force : SignalSensorKind.Voltage, reader.Header.RecordedCalibration(0).Kind);
        if (configured)
        {
            var setup = reader.Header.Configuration!.Setup;
            Assert.Equal(2, setup.Revision); Assert.Equal("P1", setup.Channels[0].Point);
            Assert.NotEqual(Guid.Empty, setup.Channels[0].Sensor!.SensorId);
            Assert.Equal(100, reader.Header.RecordedCalibration(1).Sensitivity);
            Assert.Equal(setup.Channels[0].Id, reader.Header.Configuration.ForPhysicalChannel("test/0").Id);
        }
        else Assert.Null(reader.Header.Configuration);
    }

    [Theory]
    [InlineData("missing")] [InlineData("old_signature")] [InlineData("zero_sensitivity")]
    [InlineData("duplicate_route")] [InlineData("missing_revision")] [InlineData("null_name")]
    public async Task InvalidSnapshotIsRejectedEvenWithAnUpdatedHeaderHash(string defect)
    {
        var path = await Write(); var bytes = await File.ReadAllBytesAsync(path);
        var length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(8));
        var header = JsonNode.Parse(bytes.AsSpan(12, length))!.AsObject();
        var setup = header["configuration"]!["setup"]!;
        switch (defect)
        {
            case "missing": header.Remove("configuration"); break;
            case "zero_sensitivity": setup["channels"]![0]!["sensor"]!["calibration"]!["sensitivity"] = 0; break;
            case "duplicate_route": header["configuration"]!["routes"]![1]!["physicalChannel"] = "test/0"; break;
            case "missing_revision": setup.AsObject().Remove("revision"); break;
            case "null_name": setup["channels"]![0]!["name"] = null; break;
        }
        var json = Encoding.UTF8.GetBytes(header.ToJsonString()); var prefix = bytes[..12];
        if (defect == "old_signature") prefix[7] = (byte)'1';
        BinaryPrimitives.WriteInt32LittleEndian(prefix.AsSpan(8), json.Length);
        await File.WriteAllBytesAsync(path, [..prefix, ..json, ..SHA256.HashData(json), ..bytes[(12 + length + 32)..]]);
        await Assert.ThrowsAsync<FormatException>(() => SignalFileReader.OpenAsync(path));
    }

    [Fact]
    public async Task ProjectRoundtripRetainsStableIdentityAndLegacyProjectHasNoInventedSensor()
    {
        var store = new ProjectStore(); var empty = new ModalProject(null, null, null, null, null); var setup = SignalFixture.Setup();
        var project = new ModalProject(empty.Measurements, empty.SelectedMeasurementId, signalSetup: setup);
        var path = PathFor("project.mtproj"); await store.SaveFileAsync(path, project);
        var restored = (await store.ReadFileAsync(path)).SignalSetup!;
        Assert.Equal(setup.Id, restored.Id); Assert.Equal(setup.Revision, restored.Revision); Assert.Equal(setup.Channels, restored.Channels);
        var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!; json["version"] = 10;
        await File.WriteAllTextAsync(path, json.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(path));
        json.AsObject().Remove("signalSetup"); json.AsObject().Remove("signalSensors"); await File.WriteAllTextAsync(path, json.ToJsonString());
        Assert.Null((await store.ReadFileAsync(path)).SignalSetup);
    }

    [Fact]
    public async Task ProjectVersion11RejectsNewPhysicalBindingEvenWithTwoChannels()
    {
        var original = SignalFixture.Setup();
        var setup = new SignalSetup(original.Id, original.Revision, original.Channels.Select((c, i) => c with { InputChannel = $"test/{i}" }).ToArray());
        var store = new ProjectStore(); var empty = new ModalProject(null, null, null, null, null);
        var path = PathFor("bound.mtproj");
        await store.SaveFileAsync(path, new ModalProject(empty.Measurements, empty.SelectedMeasurementId, signalSetup: setup));
        Assert.Equal(setup.Channels, (await store.ReadFileAsync(path)).SignalSetup!.Channels);
        var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!; json["version"] = 11;
        await File.WriteAllTextAsync(path, json.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(path));
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task BoundPairUsesVersion3AndRejectsDowngradeOrConflictingRoute(bool conflictingRoute)
    {
        var original = SignalFixture.Setup();
        var setup = new SignalSetup(original.Id, original.Revision, original.Channels.Select((c, i) => c with { InputChannel = $"test/{i}" }).ToArray());
        var path = PathFor("bound.mtsignal");
        await using (var writer = await SignalFileWriter.CreateAsync(path, SignalFixture.Header().WithSetup(setup)))
        { await writer.AppendAsync(SignalFixture.Block(0)); await writer.CompleteAsync(new(1024, DateTimeOffset.UtcNow, SignalCompletion.Stopped, "")); }
        using (var reader = await SignalFileReader.OpenAsync(path)) Assert.Equal(setup.Channels, reader.Header.Configuration!.Setup.Channels);
        var bytes = await File.ReadAllBytesAsync(path); Assert.Equal("MTSIG003", Encoding.ASCII.GetString(bytes, 0, 8));
        if (!conflictingRoute) { bytes[7] = (byte)'2'; await File.WriteAllBytesAsync(path, bytes); }
        else
        {
            var length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(8));
            var header = JsonNode.Parse(bytes.AsSpan(12, length))!;
            header["configuration"]!["setup"]!["channels"]![0]!["inputChannel"] = "test/other";
            var json = Encoding.UTF8.GetBytes(header.ToJsonString()); var prefix = bytes[..12];
            BinaryPrimitives.WriteInt32LittleEndian(prefix.AsSpan(8), json.Length);
            await File.WriteAllBytesAsync(path, [..prefix, ..json, ..SHA256.HashData(json), ..bytes[(12 + length + 32)..]]);
        }
        await Assert.ThrowsAsync<FormatException>(() => SignalFileReader.OpenAsync(path));
    }
}
