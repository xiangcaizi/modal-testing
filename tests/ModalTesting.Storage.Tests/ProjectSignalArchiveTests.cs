using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Projects;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Storage.Tests;

public sealed class ProjectSignalArchiveTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("project-signals-").FullName;
    private readonly ProjectStore store = new();
    private string FilePath(string name) => Path.Combine(directory, name);
    private static ModalProject Empty() => new(null, null, null, null, null);
    private static ModalProject Project(params ProjectSignalRecord[] entries) => ProjectStore.WithSignals(Empty(), new(entries.LastOrDefault()?.Record.Id, entries));
    private async Task<ProjectSignalRecord> Record(int channels = 4)
    {
        var path = FilePath(Guid.NewGuid().ToString("N") + ".mtsignal");
        var header = new SignalHeader(Guid.NewGuid(), DateTimeOffset.UtcNow, SignalOrigin.Simulation, "Archive fixture", "TEST", 4096, 4096,
            Enumerable.Range(0, channels).Select(i => new SignalChannel($"C{i}", $"test/{i}", "V", "DC", 10, 0)).ToArray()).WithSetup(SignalSetup.VoltageChannels(channels));
        await using (var writer = await SignalFileWriter.CreateAsync(path, header))
        {
            await writer.AppendAsync(new(0, channels, Enumerable.Range(0, 1024 * channels).Select(i => i * .001)));
            await writer.CompleteAsync(new(1024, DateTimeOffset.UtcNow, SignalCompletion.Stopped, ""));
        }
        var input = new SignalCalibrationInput(SignalSensorKind.Voltage, "", SignalSensitivityUnit.None, SignalOutputUnit.Volt);
        var draft = new SignalAnalysisDraft(channels - 1, "0", "0.25", "1024", 50, SignalWindow.Hann, true, 0,
            channels == 2 ? input : null, channels == 2 ? input : null, channels == 2 ? null : Enumerable.Repeat(input, channels).ToArray());
        return new(new(path, header.Id, 1024, 4096, SignalCompletion.Stopped, header.StartedUtc, header.Origin, "原始备注", draft));
    }
    [Theory] [InlineData(1)] [InlineData(2)] [InlineData(16)]
    public async Task ArchiveCopiesAllSamplesUsesRelativePathsAndSaveAsCanMoveIndependently(int channels)
    {
        var entry = await Record(channels); var hash = await ProjectStore.HashSignalAsync(entry.Record.Path);
        var target = FilePath("工程.mtproj"); var saved = await store.SaveArchiveAsync(target, Project(entry));
        var archived = Assert.Single(saved.Signals!.Records);
        Assert.Equal(hash, archived.Sha256); Assert.NotEqual(entry.Record.Path, archived.Record.Path);
        var json = JsonNode.Parse(await File.ReadAllTextAsync(target))!;
        Assert.False(Path.IsPathRooted((string)json["signals"]!["records"]![0]!["record"]!["path"]!));
        var modified = File.GetLastWriteTimeUtc(archived.Record.Path);
        await store.SaveFileAsync(target, saved); Assert.Equal(modified, File.GetLastWriteTimeUtc(archived.Record.Path));
        var copyDirectory = Directory.CreateDirectory(FilePath("copy")).FullName;
        var copied = await store.SaveArchiveAsync(Path.Combine(copyDirectory, "副本.mtproj"), saved);
        File.Delete(entry.Record.Path); File.Delete(archived.Record.Path);
        var moved = FilePath("搬移后"); Directory.Move(copyDirectory, moved);
        var restored = await store.ReadFileAsync(Path.Combine(moved, "副本.mtproj"));
        using var reader = await ProjectStore.OpenArchivedSignalAsync(restored.Signals!.Records[0]);
        Assert.Equal(channels, reader.Header.Channels.Count); Assert.Equal(hash, await ProjectStore.HashSignalAsync(reader.FilePath));
        Assert.Equal(entry.Record.Note, restored.Signals.Records[0].Record.Note);
        Assert.False(File.Exists(copied.Signals!.Records[0].Record.Path));
    }
    [Theory] [InlineData("missing")] [InlineData("space")] [InlineData("cancel")]
    public async Task FailedArchiveLeavesPreviousManifestAndRemovesOnlyNewCopies(string failure)
    {
        var target = FilePath("safe.mtproj"); await store.SaveFileAsync(target, Empty());
        var before = await File.ReadAllBytesAsync(target); var first = await Record(); var second = await Record();
        if (failure == "missing") File.Delete(second.Record.Path);
        using var cancellation = new CancellationTokenSource();
        var progress = new CallbackProgress(message => { if (failure == "cancel" && message.Contains("正在提交")) cancellation.Cancel(); });
        await Assert.ThrowsAnyAsync<Exception>(() => store.SaveArchiveAsync(target, Project(first, second), cancellation.Token, progress,
            failure == "space" ? new NoSpace() : null));
        Assert.Equal(before, await File.ReadAllBytesAsync(target));
        Assert.Empty(Directory.GetFiles(FilePath("safe.data")));
        Assert.True(File.Exists(first.Record.Path));
    }
    [Fact]
    public async Task ConflictingArchiveFileAndConcurrentWriterAreNotOverwritten()
    {
        var target = FilePath("safe.mtproj"); var entry = await Record();
        var saved = await store.SaveArchiveAsync(target, Project(entry)); var before = await File.ReadAllBytesAsync(target);
        var data = saved.Signals!.Records[0].Record.Path; await File.WriteAllTextAsync(data, "conflicting file");
        await Assert.ThrowsAsync<IOException>(() => store.SaveFileAsync(target, Project(entry)));
        Assert.Equal("conflicting file", await File.ReadAllTextAsync(data)); Assert.Equal(before, await File.ReadAllBytesAsync(target));
        using var lease = new FileStream(target + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        await Assert.ThrowsAsync<IOException>(() => store.SaveFileAsync(target, Empty()));
        Assert.Equal(before, await File.ReadAllBytesAsync(target));
    }
    [Theory] [InlineData("parent")] [InlineData("absolute")] [InlineData("hash")] [InlineData("duplicate")] [InlineData("version")]
    public async Task InvalidArchiveManifestsAreRejectedBeforeResolvingData(string defect)
    {
        var target = FilePath("invalid.mtproj"); await store.SaveFileAsync(target, Project(await Record()));
        var json = JsonNode.Parse(await File.ReadAllTextAsync(target))!; var entry = json["signals"]!["records"]![0]!;
        switch (defect)
        {
            case "parent": entry["record"]!["path"] = "../external.mtsignal"; break;
            case "absolute": entry["record"]!["path"] = FilePath("outside.mtsignal"); break;
            case "hash": entry["sha256"] = "broken"; break;
            case "duplicate": json["signals"]!["records"]!.AsArray().Add(entry.DeepClone()); break;
            case "version": json["version"] = 12; break;
        }
        await File.WriteAllTextAsync(target, json.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(target));
    }
    [Theory] [InlineData("algorithm")] [InlineData("draft")] [InlineData("calibrations")]
    public async Task SavedAnalysisCannotDescribeAnotherDraftOrAnUnknownAlgorithm(string defect)
    {
        var entry = await Record(); var options = new SignalAnalysisOptions(3, 0, 1024, 1024, 50, SignalWindow.Hann, true,
            SignalCalibrationSet.From(Enumerable.Repeat(SignalCalibration.Voltage, 4).ToArray()));
        entry = entry with { Analysis = new(ProjectSignalAnalysis.CurrentAlgorithm, options) };
        var target = FilePath("analysis.mtproj"); await store.SaveFileAsync(target, Project(entry));
        var json = JsonNode.Parse(await File.ReadAllTextAsync(target))!; var record = json["signals"]!["records"]![0]!;
        if (defect == "algorithm") record["analysis"]!["algorithm"] = "unknown";
        if (defect == "draft") record["record"]!["draft"]!["startSeconds"] = "incomplete";
        if (defect == "calibrations") record["analysis"]!["options"]!["calibrations"] = null;
        await File.WriteAllTextAsync(target, json.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(target));
    }
    public void Dispose() => Directory.Delete(directory, true);
    private sealed class NoSpace : ISignalSpaceProbe { public long AvailableBytes(string directory) => 0; }
    private sealed class CallbackProgress(Action<string> action) : IProgress<string> { public void Report(string value) => action(value); }
}
