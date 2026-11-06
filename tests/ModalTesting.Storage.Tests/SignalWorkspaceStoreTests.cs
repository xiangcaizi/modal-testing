using System.Text.Json.Nodes;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Storage.Tests;

public sealed class SignalWorkspaceStoreTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "signal-workspace-store-" + Guid.NewGuid().ToString("N"));
    private string Target => Path.Combine(directory, "workspace.json");
    [Fact]
    public void OnlyOneWriterLeaseCanBeHeldAndDisposalPermitsReopening()
    {
        var first = new SignalWorkspaceStore(Target); var second = new SignalWorkspaceStore(Target);
        using (first.AcquireWriterLease()) Assert.ThrowsAny<IOException>(() => second.AcquireWriterLease());
        using var reopened = second.AcquireWriterLease();
    }
    private SignalWorkspace Valid()
    {
        var input = new SignalCalibrationInput(SignalSensorKind.Voltage, "1", SignalSensitivityUnit.None, SignalOutputUnit.Volt);
        var draft = new SignalAnalysisDraft(0, "", "unfinished", "1024", 50, SignalWindow.Hann, true, 0, input, input);
        var entry = new SignalRecentRecord(Path.Combine(directory, "raw.mtsignal"), Guid.NewGuid(), 4096, 4096,
            SignalCompletion.Stopped, DateTimeOffset.UtcNow, SignalOrigin.Simulation, "备注", draft);
        return SignalWorkspace.Empty with { ActiveId = entry.Id, Records = [entry] };
    }

    [Fact]
    public async Task MissingStoreIsEmptyAndRoundTripPreservesDraftText()
    {
        var store = new SignalWorkspaceStore(Target); Assert.Empty((await store.ReadAsync()).Records);
        var state = Valid(); await store.SaveAsync(state); var read = await store.ReadAsync();
        Assert.Equal(state.ActiveId, read.ActiveId); Assert.Equal(state.Records[0], Assert.Single(read.Records));
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Theory]
    [InlineData("version")]
    [InlineData("unknown")]
    [InlineData("identity")]
    [InlineData("duplicate")]
    [InlineData("null-draft")]
    [InlineData("invalid-channel")]
    [InlineData("wrong-unit")]
    [InlineData("relative-path")]
    public async Task InvalidShapeAndFutureVersionsDoNotChangeExistingFile(string defect)
    {
        var store = new SignalWorkspaceStore(Target); await store.SaveAsync(Valid());
        var json = JsonNode.Parse(await File.ReadAllTextAsync(Target))!; var record = json["records"]![0]!;
        switch (defect)
        {
            case "version": json["version"] = 99; break;
            case "unknown": json["mystery"] = true; break;
            case "identity": json["activeId"] = Guid.NewGuid(); break;
            case "duplicate": json["records"]!.AsArray().Add(record.DeepClone()); break;
            case "null-draft": record["draft"] = null; break;
            case "invalid-channel": record["draft"]!["channel"] = 2; break;
            case "wrong-unit": record["draft"]!["channel1"]!["outputUnit"] = "Newton"; break;
            case "relative-path": record["path"] = "raw.mtsignal"; break;
        }
        var bytes = System.Text.Encoding.UTF8.GetBytes(json.ToJsonString()); await File.WriteAllBytesAsync(Target, bytes);
        await Assert.ThrowsAnyAsync<Exception>(() => store.ReadAsync()); Assert.Equal(bytes, await File.ReadAllBytesAsync(Target));
    }

    [Fact]
    public async Task CancelledOrInvalidSavePreservesPreviousWorkspaceAndLeavesNoTemporaryFile()
    {
        var store = new SignalWorkspaceStore(Target); var state = Valid(); await store.SaveAsync(state);
        var bytes = await File.ReadAllBytesAsync(Target); using var cancel = new CancellationTokenSource(); cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.SaveAsync(state, cancel.Token));
        await Assert.ThrowsAsync<FormatException>(() => store.SaveAsync(state with { Records = Enumerable.Repeat(state.Records[0], 31).ToArray() }));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Target)); Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Fact]
    public async Task VersionOneDraftCanBeReadAndUpgradedWithoutLosingUnfinishedText()
    {
        var store = new SignalWorkspaceStore(Target); var legacy = Valid() with { Version = 1 };
        await store.SaveAsync(legacy);
        Assert.DoesNotContain("\"regions\"", await File.ReadAllTextAsync(Target));
        var read = await store.ReadAsync(); Assert.Equal(1, read.Version); Assert.Null(read.Records[0].Regions);
        var region = new SignalRegion(Guid.NewGuid(), "稳定", "保留的备注", new(0, 0, 4096, 1024, 50, SignalWindow.Hann, true, SignalCalibrationSet.Voltage), true);
        var upgraded = read with { Version = 2, Records = [read.Records[0] with { Regions = new(region.Id, [region]) }] };
        await store.SaveAsync(upgraded); var restored = await store.ReadAsync();
        Assert.Equal(2, restored.Version); Assert.Equal("unfinished", restored.Records[0].Draft.EndSeconds);
        Assert.Equal(region, Assert.Single(restored.Records[0].Regions!.Regions));
        var bytes = await File.ReadAllBytesAsync(Target);
        await Assert.ThrowsAsync<FormatException>(() => store.SaveAsync(upgraded with { Version = 1 }));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Target));
    }

    [Fact]
    public async Task InvalidRegionsCannotReplaceAValidWorkspace()
    {
        var store = new SignalWorkspaceStore(Target); var state = Valid(); await store.SaveAsync(state);
        var bytes = await File.ReadAllBytesAsync(Target);
        var region = new SignalRegion(Guid.NewGuid(), "越界", "", new(0, 4000, 4096, 1024, 50, SignalWindow.Hann, true, SignalCalibrationSet.Voltage), true);
        await Assert.ThrowsAnyAsync<ArgumentException>(() => store.SaveAsync(state with { Records = [state.Records[0] with { Regions = new(region.Id, [region]) }] }));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Target)); Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Fact]
    public async Task OversizedWorkspaceIsRejectedBeforeParsing()
    {
        Directory.CreateDirectory(directory); await File.WriteAllBytesAsync(Target, new byte[8 * 1048576 + 1]);
        await Assert.ThrowsAsync<FormatException>(() => new SignalWorkspaceStore(Target).ReadAsync());
    }

    [Fact]
    public async Task LockedDestinationPreservesPreviousFileAndCleansTemporaryOutput()
    {
        var store = new SignalWorkspaceStore(Target); await store.SaveAsync(Valid()); var bytes = await File.ReadAllBytesAsync(Target);
        using (var held = new FileStream(Target, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var error = await Record.ExceptionAsync(() => store.SaveAsync(Valid()));
            Assert.True(error is IOException or UnauthorizedAccessException, error?.ToString() ?? "Locked destination was replaced.");
        }
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Target)); Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    public void Dispose() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
}
