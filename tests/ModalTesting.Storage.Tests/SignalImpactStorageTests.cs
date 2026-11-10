using System.Text.Json.Nodes;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Storage.Tests;

public sealed class SignalImpactStorageTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("impact-review-").FullName;
    private static ModalProject Project()
    {
        var old = SignalTransferFixture.Spectrum(); var review = new SignalImpactReview(new(10, 64), [0],
            [new(64, 0, SignalImpactFlags.None, 0, 0, new string('B', 64), ImpactDecision.Accepted, ""),
             new(1088, 0, SignalImpactFlags.None, 0, 0, new string('C', 64), ImpactDecision.Rejected, "排除异常试次"),
             new(2112, 0, SignalImpactFlags.None, 0, 0, new string('D', 64), ImpactDecision.Pending, "")]);
        var spectrum = new SignalTransferSpectrum(old.Source with { Impacts = review }, old.Bins.Select(b => b.Density));
        var input = new SignalTransferInput(spectrum, 90, 150);
        var measurement = new Measurement(MeasurementDefinition.Unspecified(), new(input.Response, view: new(90, 150, CurveKind.Magnitude), signalTransfer: input));
        return new([measurement], measurement.Definition.Id);
    }
    [Fact] public async Task DecisionsAndProvenanceRoundTripAndExportsIdentifyImpactMode()
    {
        var store = new ProjectStore(); var path = Path.Combine(directory, "review.mtproj"); var project = Project();
        await store.SaveFileAsync(path, project); var copy = await store.ReadFileAsync(path);
        Assert.Equal(project.SelectedMeasurement.Data.SignalTransfer!.Spectrum.Fingerprint, copy.SelectedMeasurement.Data.SignalTransfer!.Spectrum.Fingerprint);
        Assert.Equal(project.SelectedMeasurement.Data.SignalTransfer.Spectrum.Source.Impacts!.Candidates, copy.SelectedMeasurement.Data.SignalTransfer.Spectrum.Source.Impacts!.Candidates);
        var export = ResultExport.Prepare(copy, new(ExportSource.ImportedFrf, ExportContent.Curve, ExportFormat.Csv));
        var csv = Path.Combine(directory, "review.csv"); await new ResultExportWriter().WriteFileAsync(csv, export);
        Assert.Contains("RecordedImpactH1", await File.ReadAllTextAsync(csv)); Assert.Contains(SignalTransferSpectrum.ImpactAlgorithm, await File.ReadAllTextAsync(csv));
        var report = AnalysisReport.Prepare(copy, ExportSource.ImportedFrf, "review", "test", "test");
        Assert.Contains(report.Fields, f => f.Value.Contains("排除异常试次"));
        await store.SaveFileAsync(Path.Combine(directory, "copy.mtproj"), copy);
        Assert.NotNull((await store.ReadFileAsync(Path.Combine(directory, "copy.mtproj"))).SelectedMeasurement.Data.SignalTransfer!.Spectrum.Source.Impacts);
    }
    [Theory] [InlineData("decision")] [InlineData("position")] [InlineData("algorithm")] [InlineData("version")] [InlineData("quality")] [InlineData("calibrations")]
    public async Task TamperedDecisionsOffsetsQualityAndDowngradeAreRejected(string mutation)
    {
        var store = new ProjectStore(); var path = Path.Combine(directory, "bad.mtproj"); await store.SaveFileAsync(path, Project());
        var root = JsonNode.Parse(await File.ReadAllTextAsync(path))!; var transfer = root["measurements"]![0]!["signalTransfer"]!;
        var candidate = transfer["source"]!["impacts"]!["candidates"]![0]!;
        if (mutation == "decision") candidate["decision"] = "Pending";
        if (mutation == "position") candidate["triggerSample"] = 64 + 2048;
        if (mutation == "quality") candidate["worstTailRatio"] = 1;
        if (mutation == "calibrations") transfer["source"]!["options"]!["calibrations"] = null;
        if (mutation == "algorithm") transfer["algorithm"] = SignalTransferSpectrum.Algorithm;
        if (mutation == "version") root["version"] = 15;
        await File.WriteAllTextAsync(path, root.ToJsonString()); await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(path));
    }
    public void Dispose() => Directory.Delete(directory, true);
}
