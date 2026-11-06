using System.Buffers.Binary;
using System.Text.Json.Nodes;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Storage.Tests;

public sealed class SignalFileTests : IDisposable
{
    [Fact]
    public async Task OpeningReportsBytesAndCancellationReleasesTheFile()
    {
        var path = await Write(300); var reports = new List<SignalOperationProgress>();
        using (var reader = await SignalFileReader.OpenAsync(path, progress: new InlineProgress(reports.Add)))
        {
            Assert.Equal(0, reports[0].Percent); Assert.Equal(100, reports[^1].Percent);
            Assert.Equal(new FileInfo(path).Length, reports[^1].Completed);
            Assert.True(reports.Zip(reports.Skip(1)).All(p => p.First.Completed <= p.Second.Completed));
        }
        using var cancel = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SignalFileReader.OpenAsync(path, cancel.Token, new InlineProgress(_ => cancel.Cancel())));
        using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }
    [Theory]
    [InlineData("time")] [InlineData("spectrum")] [InlineData("recipe")]
    public async Task CancellingAnExportPreservesThePreviousOutputAndRemovesTemporaryFiles(string kind)
    {
        using var reader = await SignalFileReader.OpenAsync(await Write());
        var options = new SignalAnalysisOptions(0, 0, 4096, 1024, 50, SignalWindow.Hann, true);
        var result = new SignalAnalysisResult(reader.Header, reader.Footer, options, new(4096, 0, 0, 1, 1, 1), [],
            Enumerable.Range(0, 2049).Select(i => new SignalSpectrumPoint(i, 1, 1, 1)).ToArray(), 7, 0);
        var path = PathFor("existing." + (kind == "recipe" ? "json" : "csv")); await File.WriteAllTextAsync(path, "keep-existing");
        using var cancel = new CancellationTokenSource();
        var progress = new InlineProgress(_ => cancel.Cancel());
        if (kind == "recipe") cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => kind switch
        {
            "time" => SignalAnalysisFiles.ExportTimeAsync(path, reader, options, cancel.Token, progress),
            "spectrum" => SignalAnalysisFiles.ExportSpectrumAsync(path, result, cancel.Token, progress),
            _ => SignalAnalysisFiles.SaveRecipeAsync(path, reader.FilePath, reader.SampleCount, result, cancel.Token)
        });
        Assert.Equal("keep-existing", await File.ReadAllTextAsync(path)); Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }
    [Fact]
    public async Task SampleExportReportsCompletedRows()
    {
        using var reader = await SignalFileReader.OpenAsync(await Write()); var reports = new List<SignalOperationProgress>();
        await SignalAnalysisFiles.ExportTimeAsync(PathFor("progress.csv"), reader, new(0, 0, 4096, 1024, 50, SignalWindow.Hann, true), progress: new InlineProgress(reports.Add));
        Assert.Equal(0, reports[0].Completed); Assert.Equal(4096, reports[^1].Completed); Assert.Equal(100, reports[^1].Percent);
        Assert.Equal(4097, File.ReadLines(PathFor("progress.csv")).Count());
    }
    private sealed class InlineProgress(Action<SignalOperationProgress> action) : IProgress<SignalOperationProgress>
    { public void Report(SignalOperationProgress value) => action(value); }

    [Theory]
    [InlineData(1)] [InlineData(2)]
    public async Task RecipeVersionsRestoreVoltageOrBothChannelCalibrations(int version)
    {
        var header = SignalFixture.Header(); var set = new SignalCalibrationSet(
            new(SignalSensorKind.Force, 10, SignalSensitivityUnit.MillivoltsPerNewton, SignalOutputUnit.Newton),
            new(SignalSensorKind.Acceleration, 100, SignalSensitivityUnit.MillivoltsPerG, SignalOutputUnit.G));
        var options = new SignalAnalysisOptions(1, 0, 1024, 1024, 50, SignalWindow.Hann, true, set);
        var result = new SignalAnalysisResult(header, new(1024, DateTimeOffset.UtcNow, SignalCompletion.Stopped, ""), options, new(1024, 0, -1, 1, .7, .7), [], [], 1, 0);
        var path = PathFor("analysis.json"); await SignalAnalysisFiles.SaveRecipeAsync(path, PathFor(), 1024, result);
        if (version == 1)
        {
            var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!; json["version"] = 1; json["options"]!.AsObject().Remove("calibrations");
            await File.WriteAllTextAsync(path, json.ToJsonString());
        }
        var restored = await SignalAnalysisFiles.ReadRecipeAsync(path);
        Assert.Equal(version, restored.Version);
        if (version == 1) Assert.Equal(SignalCalibration.Voltage, restored.Options.CalibrationForChannel());
        else Assert.Equal(set, restored.Options.Calibrations);
    }

    [Theory]
    [InlineData("missing")] [InlineData("null_channel")] [InlineData("zero")] [InlineData("mismatch")] [InlineData("v1_with_calibration")]
    public async Task BrokenCalibrationRecipeIsRejectedWithoutAssumingVolts(string defect)
    {
        var result = new SignalAnalysisResult(SignalFixture.Header(), new(1024, DateTimeOffset.UtcNow, SignalCompletion.Stopped, ""),
            new(0, 0, 1024, 1024, 50, SignalWindow.Hann, true), new(1024, 0, 0, 0, 0, 0), [], [], 1, 0);
        var path = PathFor("analysis.json"); await SignalAnalysisFiles.SaveRecipeAsync(path, PathFor(), 1024, result);
        var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        if (defect == "missing") json["options"]!.AsObject().Remove("calibrations");
        if (defect == "null_channel") json["options"]!["calibrations"]!["channel2"] = null;
        if (defect == "zero") json["options"]!["calibrations"]!["channel1"]!["sensitivity"] = 0;
        if (defect == "mismatch") json["options"]!["calibrations"]!["channel1"]!["outputUnit"] = "Newton";
        if (defect == "v1_with_calibration") json["version"] = 1;
        await File.WriteAllTextAsync(path, json.ToJsonString());
        var e = await Record.ExceptionAsync(() => SignalAnalysisFiles.ReadRecipeAsync(path));
        Assert.True(e is ArgumentException or FormatException);
    }

    [Fact]
    public async Task TimeCsvKeepsRawVoltageAlongsideConvertedSamplesAndCalibration()
    {
        using var reader = await SignalFileReader.OpenAsync(await Write(1));
        var options = new SignalAnalysisOptions(0, 0, 1024, 1024, 50, SignalWindow.Hann, true,
            new(new(SignalSensorKind.Acceleration, 100, SignalSensitivityUnit.MillivoltsPerG, SignalOutputUnit.G), SignalCalibration.Voltage));
        var path = PathFor("converted.csv"); await SignalAnalysisFiles.ExportTimeAsync(path, reader, options);
        var lines = await File.ReadAllLinesAsync(path);
        Assert.Contains("value_V,converted_value,converted_unit", lines[0]);
        var row = lines[2].Split(',').Select(s => s.Trim('"')).ToArray();
        Assert.Equal("1", row[6]); Assert.Equal("10", row[7]); Assert.Equal("g", row[8]);
        Assert.Equal("100", row[10]); Assert.Equal("mV/g", row[11]); Assert.Equal("10", row[12]);
    }

    private readonly string directory = Path.Combine(Path.GetTempPath(), "modal-signal-tests-" + Guid.NewGuid().ToString("N"));
    private string PathFor(string name = "record.mtsignal") { Directory.CreateDirectory(directory); return Path.Combine(directory, name); }
    public void Dispose() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    private async Task<string> Write(int blocks = 4, bool finish = true)
    {
        var path = PathFor(); await using var writer = await SignalFileWriter.CreateAsync(path, SignalFixture.Header(4096.25));
        for (var i = 0; i < blocks; i++) await writer.AppendAsync(SignalFixture.Block(i * 1024));
        if (finish) await writer.CompleteAsync(new(blocks * 1024, DateTimeOffset.UtcNow, SignalCompletion.Stopped, ""));
        return path;
    }
    [Fact]
    public async Task ReopenPreservesMetadataAndReadsBothChannelsAcrossSparseIndexBoundaries()
    {
        using var reader = await SignalFileReader.OpenAsync(await Write(600));
        Assert.Equal(614400, reader.SampleCount); Assert.Equal(4096.25, reader.Header.ActualRateHz);
        Assert.Equal(SignalCompletion.Stopped, reader.Footer.Completion); Assert.Equal(SignalOrigin.Simulation, reader.Header.Origin);
        foreach (var start in new[] { 0, 1023, 256 * 1024 - 37, 512 * 1024 + 13 })
        {
            Assert.Equal(Enumerable.Range(start, 4097).Select(x => (double)x), await reader.ReadChannelAsync(0, start, 4097));
            Assert.Equal(Enumerable.Range(start, 4097).Select(x => -(double)x), await reader.ReadChannelAsync(1, start, 4097));
        }
        Assert.Equal(614399, (await reader.ReadChannelAsync(0, reader.SampleCount - 1, 1))[0]);
    }
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task TruncatedTailRecoversOnlyVerifiedCompleteBlocks(int tail)
    {
        var path = await Write(finish: false); var original = new FileInfo(path).Length;
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Write))
        {
            if (tail == 1) file.SetLength(original - 10); // incomplete data payload
            if (tail == 2) { file.Position = original; file.Write("END!"u8); file.Write([128, 0]); } // incomplete footer length
        }
        using var reader = await SignalFileReader.OpenAsync(path);
        Assert.Equal(tail == 1 ? 3072 : 4096, reader.SampleCount);
        Assert.Equal(SignalCompletion.Interrupted, reader.Footer.Completion);
        Assert.Equal(reader.SampleCount - 1, (await reader.ReadChannelAsync(0, reader.SampleCount - 1, 1))[0]);
    }
    [Theory]
    [InlineData("header")]
    [InlineData("payload")]
    [InlineData("sequence")]
    [InlineData("extra")]
    public async Task CorruptCompleteDataIsRejectedInsteadOfSilentlyRecovered(string defect)
    {
        var path = await Write(); var data = await File.ReadAllBytesAsync(path);
        var first = 12 + BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8)) + 32;
        var offset = defect switch { "header" => 16, "payload" => first + 48 + 5, "sequence" => first + 8, _ => -1 };
        if (offset >= 0) data[offset] ^= 1; else data = [..data, 42];
        await File.WriteAllBytesAsync(path, data);
        await Assert.ThrowsAsync<FormatException>(() => SignalFileReader.OpenAsync(path));
    }
    [Fact]
    public async Task CreateNeverOverwritesAndWriterRejectsDiscontinuity()
    {
        var path = await Write(); var before = await File.ReadAllBytesAsync(path);
        await Assert.ThrowsAsync<IOException>(() => SignalFileWriter.CreateAsync(path, SignalFixture.Header()));
        Assert.Equal(before, await File.ReadAllBytesAsync(path));
        await using var writer = await SignalFileWriter.CreateAsync(PathFor("gap.mtsignal"), SignalFixture.Header());
        await Assert.ThrowsAsync<InvalidDataException>(() => writer.AppendAsync(SignalFixture.Block(1)));
    }
    [Fact]
    public async Task RangeBoundsAndCancellationAreEnforced()
    {
        var path = await Write(); using var reader = await SignalFileReader.OpenAsync(path);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => reader.ReadChannelAsync(0, 4095, 2));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => reader.ReadChannelAsync(2, 0, 1));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SignalFileReader.OpenAsync(path, new(true)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.ReadChannelAsync(0, 0, 100, new(true)));
    }
    [Fact]
    public async Task OverviewStaysBoundedAndRetainsGlobalExtremaAfterCompaction()
    {
        var path = PathFor(); await using (var writer = await SignalFileWriter.CreateAsync(path, SignalFixture.Header()))
        {
            for (var i = 0; i < 5000; i++) await writer.AppendAsync(SignalFixture.Block(i * 8, 8));
            await writer.CompleteAsync(new(40000, DateTimeOffset.UtcNow, SignalCompletion.Stopped, ""));
        }
        using var reader = await SignalFileReader.OpenAsync(path);
        var points = reader.Overview(0); Assert.InRange(points.Count, 1, 4096);
        Assert.Equal(0, points.Min(p => p.Value)); Assert.Equal(39999, points.Max(p => p.Value));
        Assert.True(points.Zip(points.Skip(1)).All(p => p.First.Seconds <= p.Second.Seconds));
    }

    [Fact]
    public async Task CsvEscapesExternalFormulaTextAndCancellationKeepsExistingOutput()
    {
        var basic = SignalFixture.Header();
        var header = new SignalHeader(basic.Id, basic.StartedUtc, basic.Origin, basic.Device, basic.SerialNumber, 4096, 4096,
            [basic.Channels[0] with { Name = "=2+3" }, basic.Channels[1]]);
        var path = PathFor();
        await using (var writer = await SignalFileWriter.CreateAsync(path, header))
        {
            await writer.AppendAsync(SignalFixture.Block(0));
            await writer.CompleteAsync(new(1024, DateTimeOffset.UtcNow, SignalCompletion.Interrupted, "unplugged"));
        }
        using var reader = await SignalFileReader.OpenAsync(path);
        var output = PathFor("time.csv"); var options = new SignalAnalysisOptions(0, 0, 1024, 1024, 50, SignalWindow.Hann, true);
        await SignalAnalysisFiles.ExportTimeAsync(output, reader, options);
        var before = await File.ReadAllTextAsync(output);
        Assert.Contains("\"'=2+3\"", before); Assert.Contains("Interrupted", before);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SignalAnalysisFiles.ExportTimeAsync(output, reader, options, new(true)));
        Assert.Equal(before, await File.ReadAllTextAsync(output)); Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Fact]
    public async Task MaximumChineseErrorMessageStillProducesAReadableInterruptedRecording()
    {
        var path = PathFor(); var message = new string('错', 4096);
        await using (var writer = await SignalFileWriter.CreateAsync(path, SignalFixture.Header()))
        {
            await writer.AppendAsync(SignalFixture.Block(0));
            await writer.CompleteAsync(new(1024, DateTimeOffset.UtcNow, SignalCompletion.Interrupted, message));
        }
        using var reader = await SignalFileReader.OpenAsync(path);
        Assert.Equal(message, reader.Footer.Message); Assert.Equal(SignalCompletion.Interrupted, reader.Footer.Completion);
    }
}
