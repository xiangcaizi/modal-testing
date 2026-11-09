using System.Text.Json.Nodes;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Storage.Tests;
public sealed class SignalRegionFilesTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "signal-regions-" + Guid.NewGuid().ToString("N"));
    public SignalRegionFilesTests() => Directory.CreateDirectory(directory);
    private string SetPath => Path.Combine(directory, "regions.mtsignalset");
    private string RawPath => Path.Combine(directory, "raw.mtsignal");
    private static SignalAnalysisOptions Options => new(0, 0, 4096, 4096, 50, SignalWindow.Hann, true, SignalCalibrationSet.Voltage);
    private readonly SignalHeader header = SignalFixture.Header();
    private SignalRecordingIdentity Identity => new(header.Id, 8192, 4096, SignalCompletion.Stopped, header.StartedUtc, header.Origin);
    private static SignalRegionGroup Group()
    {
        var region = new SignalRegion(Guid.NewGuid(), "启动", "line 1\nline 2", Options, true);
        return new(region.Id, [region, region with { Id = Guid.NewGuid(), Name = "稳定", Options = Options with { StartSample = 4096 } }]);
    }
    [Fact]
    public async Task PortableSetPreservesEveryRegionAndRelativeSourceWithoutEmbeddingResults()
    {
        var group = Group(); await SignalAnalysisFiles.SaveRegionsAsync(SetPath, RawPath, Identity, group);
        var read = await SignalAnalysisFiles.ReadRegionsAsync(SetPath);
        Assert.Equal("raw.mtsignal", read.RecordingFile); Assert.Equal(Identity, read.Identity);
        Assert.Equal(group.ActiveId, read.Group.ActiveId); Assert.Equal(group.Regions, read.Group.Regions);
        Assert.DoesNotContain("spectrum", await File.ReadAllTextAsync(SetPath));
    }
    [Theory]
    [InlineData("version")] [InlineData("duplicate")] [InlineData("range")] [InlineData("channel")] [InlineData("calibration")]
    public async Task InvalidCollectionsAreRejectedWithoutChangingTheFile(string defect)
    {
        await SignalAnalysisFiles.SaveRegionsAsync(SetPath, RawPath, Identity, Group());
        var json = JsonNode.Parse(await File.ReadAllTextAsync(SetPath))!;
        switch (defect)
        {
            case "version": json["version"] = 99; break;
            case "duplicate": json["group"]!["regions"]![1]!["name"] = "启动"; break;
            case "range": json["group"]!["regions"]![0]!["options"]!["startSample"] = 100000; break;
            case "channel": json["group"]!["regions"]![1]!["options"]!["channel"] = 1; break;
            case "calibration": json["group"]!["regions"]![0]!["options"]!["calibrations"] = null; break;
        }
        var content = json.ToJsonString(); await File.WriteAllTextAsync(SetPath, content);
        await Assert.ThrowsAnyAsync<Exception>(() => SignalAnalysisFiles.ReadRegionsAsync(SetPath)); Assert.Equal(content, await File.ReadAllTextAsync(SetPath));
    }
    [Fact]
    public async Task CancelledCollectionAndComparisonKeepTheExistingOutputAndCleanTemporaryFiles()
    {
        await File.WriteAllTextAsync(SetPath, "keep set"); using var cancel = new CancellationTokenSource(); cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SignalAnalysisFiles.SaveRegionsAsync(SetPath, RawPath, Identity, Group(), cancel.Token));
        Assert.Equal("keep set", await File.ReadAllTextAsync(SetPath));
        var csv = Path.Combine(directory, "comparison.csv"); await File.WriteAllTextAsync(csv, "keep csv");
        using var during = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SignalAnalysisFiles.ExportRegionComparisonAsync(csv, RawPath, Results(), during.Token,
            new ProgressInline(p => { if (p.Completed >= 1024) during.Cancel(); })));
        Assert.Equal("keep csv", await File.ReadAllTextAsync(csv)); Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }
    [Fact]
    public async Task ComparisonIncludesSourceSettingsUnitsQualityAndCompleteSpectraAndEscapesNames()
    {
        var rows = Results(); rows[0] = rows[0] with { Region = rows[0].Region with { Name = "=SUM(1,2)", Note = "quote\"\nline" } };
        var csv = Path.Combine(directory, "comparison.csv"); await SignalAnalysisFiles.ExportRegionComparisonAsync(csv, RawPath, rows);
        var text = await File.ReadAllTextAsync(csv);
        Assert.Contains("\"'=SUM(1,2)\"", text); Assert.Contains("quote\"\"\nline", text);
        Assert.Contains("recording_id", text); Assert.Contains("actual_rate", text); Assert.Contains("start_sample", text);
        Assert.Contains("sensitivity", text); Assert.Contains("statistics_unwindowed_interval", text); Assert.Contains("fft_first_segment_peak", text);
        var headerLine = text.IndexOf("region_id,region_name,frequency_Hz", StringComparison.Ordinal);
        Assert.Equal(4099, text[headerLine..].Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        await Assert.ThrowsAnyAsync<Exception>(() => SignalAnalysisFiles.ExportRegionComparisonAsync(RawPath, RawPath, rows));
    }
    [Fact]
    public async Task StaleResultsCannotOverwriteAComparison()
    {
        var csv = Path.Combine(directory, "comparison.csv"); await File.WriteAllTextAsync(csv, "original"); var rows = Results();
        rows[0] = rows[0] with { Region = rows[0].Region with { Options = Options with { RemoveMean = false } } };
        await Assert.ThrowsAsync<ArgumentException>(() => SignalAnalysisFiles.ExportRegionComparisonAsync(csv, RawPath, rows));
        Assert.Equal("original", await File.ReadAllTextAsync(csv));
    }
    private SignalRegionResult[] Results() => Group().Regions.Select(region => new SignalRegionResult(region,
        new(header, new(8192, DateTimeOffset.UtcNow, SignalCompletion.Stopped, ""), region.Options, new(4096, 0, -1, 1, .707, .707), [],
            Enumerable.Range(0, 2049).Select(i => new SignalSpectrumPoint(i, 1, .5, .5)).ToArray(), 1, 0))).ToArray();
    private sealed class ProgressInline(Action<SignalOperationProgress> action) : IProgress<SignalOperationProgress> { public void Report(SignalOperationProgress value) => action(value); }
    public void Dispose() => Directory.Delete(directory, true);
}
