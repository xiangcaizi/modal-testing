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
    [Theory]
    [InlineData(ExportSource.ImportedFrf)]
    [InlineData(ExportSource.SignalH1)]
    public async Task SingleImpactAdviceAndProcessingStayConsistentInReportsAndSavedExports(ExportSource source)
    {
        var project = Project(); var spectrum = project.SelectedMeasurement.Data.SignalTransfer!.Spectrum;
        Assert.Contains(spectrum.Warnings, w => w.Contains("只有一次已接受敲击") && w.Contains("独立敲击"));
        Assert.DoesNotContain(spectrum.Warnings, w => w.Contains("增加记录长度") || w.Contains("重叠分段"));
        Assert.All(spectrum.Bins, b => Assert.Null(b.Coherence));
        var path = Path.Combine(directory, "one-impact.mtproj"); var store = new ProjectStore();
        await store.SaveFileAsync(path, project); var reopened = await store.ReadFileAsync(path);
        Assert.Equal(spectrum.Fingerprint, reopened.SelectedMeasurement.Data.SignalTransfer!.Spectrum.Fingerprint);
        var report = AnalysisReport.Prepare(reopened, source, "test", "saved", "test");
        var processing = Assert.Single(report.Fields, f => f.Name.EndsWith(" / 采样与处理")).Value;
        Assert.Contains("矩形窗", processing); Assert.Contains("预触发", processing);
        Assert.Contains("1 次敲击平均", processing); Assert.DoesNotContain("True", processing);
        Assert.Contains(report.Warnings, w => w.Contains("独立敲击"));
        foreach (var (value, name) in new[] { (project, "before.csv"), (reopened, "after.csv") })
            await new ResultExportWriter().WriteFileAsync(Path.Combine(directory, name),
                ResultExport.Prepare(value, new(source, ExportContent.Curve, ExportFormat.Csv)));
        var csv = await File.ReadAllTextAsync(Path.Combine(directory, "after.csv"));
        Assert.Equal(await File.ReadAllTextAsync(Path.Combine(directory, "before.csv")), csv);
        Assert.Contains("独立敲击", csv); Assert.DoesNotContain("增加记录长度", csv);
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
