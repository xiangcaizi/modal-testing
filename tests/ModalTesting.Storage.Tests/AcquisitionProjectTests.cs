using System.Text.Json.Nodes;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Storage.Projects;

namespace ModalTesting.Storage.Tests;

public sealed class AcquisitionProjectTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-capture-store-").FullName;
    private string PathFor => Path.Combine(directory, "capture.mtproj");
    private readonly ProjectStore store = new();
    private static ModalProject Project()
    {
        var settings = new AcquisitionSettings(1024, 256, 16, 20,
            new("力锤", "F7", "-X", SignalQuantity.Force, .02, 5),
            new("响应", "R3", "+Y", SignalQuantity.Acceleration, .05, 10));
        var samples = new VoltageSample[256]; samples[16] = new(.8, -.4); samples[50] = new(5, 10);
        var record = new ImpactRecord(Guid.NewGuid(), DateTimeOffset.UtcNow, CaptureOrigin.Simulation,
            "independent voltage fixture", settings, 1234, samples);
        var entry = new ImpactEntry(record, ImpactDecision.Rejected, "连击并削顶");
        return new(null, null, null, null, null, new AcquisitionSession(AcquisitionSettings.Default, new[] { entry }));
    }

    [Fact]
    public async Task RawVoltagesCalibrationTriggerProvenanceAndReviewRoundTrip()
    {
        var project = Project(); await store.SaveFileAsync(PathFor, project);
        var restored = (await store.ReadFileAsync(PathFor)).Acquisition!;
        var original = project.Acquisition!.Entries[0]; var copy = Assert.Single(restored.Entries);
        Assert.Equal(project.Acquisition.Settings, restored.Settings);
        Assert.Equal(original.Record.Id, copy.Record.Id); Assert.Equal(original.Record.CapturedUtc, copy.Record.CapturedUtc);
        Assert.Equal(original.Record.Origin, copy.Record.Origin); Assert.Equal(original.Record.Source, copy.Record.Source);
        Assert.Equal(original.Record.StartSample, copy.Record.StartSample); Assert.Equal(1250, copy.Record.TriggerSample);
        Assert.Equal(original.Record.Settings, copy.Record.Settings); Assert.NotEqual(restored.Settings, copy.Record.Settings);
        Assert.Equal(original.Record.Samples, copy.Record.Samples);
        Assert.Equal(original.Decision, copy.Decision); Assert.Equal(original.Reason, copy.Reason);
        Assert.True(copy.Record.HasOverload); Assert.True(copy.Record.HasPossibleDoubleImpact);
        Assert.Equal(250, copy.Record.ForcePeakNewtons); Assert.Equal(200, copy.Record.ResponsePeakSi);
    }

    [Fact]
    public async Task VersionOneWithoutAcquisitionRemainsReadableAndSavesAsCurrentVersion()
    {
        const string legacy = """
        {"format":"modal-testing-project","version":1,"applicationVersion":"0.5.0.0","savedUtc":"2026-11-05T00:00:00+00:00",
         "frf":{"source":"missing.frf","unit":"m/N","unitOrigin":"FileHeader",
         "samples":[{"frequencyHz":100,"real":1e-6,"imaginary":-2e-6},{"frequencyHz":200,"real":3e-6,"imaginary":-4e-6}]},
         "cmp":null,"fit":null,"view":{"minimumHz":100,"maximumHz":200,"curve":"Magnitude"},"selectedModeNumber":null}
        """;
        await File.WriteAllTextAsync(PathFor, legacy);
        var project = await store.ReadFileAsync(PathFor);
        Assert.Null(project.Acquisition); Assert.Equal(2, project.Frf!.Samples.Count);
        await store.SaveFileAsync(PathFor, project);
        Assert.Equal(ProjectStore.FormatVersion, (int)JsonNode.Parse(await File.ReadAllTextAsync(PathFor))!["version"]!);
        Assert.Equal(project.Frf.Samples, (await store.ReadFileAsync(PathFor)).Frf!.Samples);
    }

    [Theory]
    [InlineData("quantity")] [InlineData("sensitivity")] [InlineData("sample-rate")] [InlineData("count")]
    [InlineData("trigger")] [InlineData("voltage")] [InlineData("null-sample")] [InlineData("missing-voltage")]
    [InlineData("decision")] [InlineData("reason")] [InlineData("duplicate-id")] [InlineData("old-version")]
    [InlineData("origin")] [InlineData("null-settings")] [InlineData("missing-trigger")]
    public async Task CorruptAcquisitionIsRejectedWithoutGuessingDefaults(string defect)
    {
        await store.SaveFileAsync(PathFor, Project());
        var root = LegacyProjectJson.Parse(await File.ReadAllTextAsync(PathFor))!;
        var acquisition = root["acquisition"]!; var record = acquisition["records"]![0]!;
        switch (defect)
        {
            case "quantity": record["settings"]!["force"]!["quantity"] = "Acceleration"; break;
            case "sensitivity": record["settings"]!["force"]!["voltsPerUnit"] = 0; break;
            case "sample-rate": acquisition["settings"]!["sampleRateHz"] = 0; break;
            case "count": record["settings"]!["sampleCount"] = 257; break;
            case "trigger": record["settings"]!["preTriggerSamples"] = 17; break;
            case "voltage": record["samples"]![0]!["forceVolts"] = 6; break;
            case "null-sample": record["samples"]![0] = null; break;
            case "missing-voltage": record["samples"]![0]!.AsObject().Remove("forceVolts"); break;
            case "decision": record["decision"] = "Other"; break;
            case "reason": record["reason"] = ""; break;
            case "duplicate-id": acquisition["records"]!.AsArray().Add(record.DeepClone()); break;
            case "old-version": root["version"] = 1; break;
            case "origin": record["origin"] = "Hardware"; break;
            case "null-settings": record["settings"] = null; break;
            case "missing-trigger": record["settings"]!.AsObject().Remove("triggerNewtons"); break;
        }
        await File.WriteAllTextAsync(PathFor, root.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(PathFor));
    }
    public void Dispose() { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
}
