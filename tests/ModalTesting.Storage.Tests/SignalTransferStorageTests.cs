using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Projects;
using ModalTesting.Storage.Exports;
using ModalTesting.Core.Units;
using ModalTesting.TestSupport;
namespace ModalTesting.Storage.Tests;
public sealed class SignalTransferStorageTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("signal-transfer-").FullName;
    private string PathFor(string name) => Path.Combine(directory, name);
    private static ModalProject Project()
    {
        var input = new SignalTransferInput(SignalTransferFixture.Spectrum(), 90, 150);
        var measurement = new Measurement(MeasurementDefinition.Unspecified(), new(input.Response, view: new(90, 150, CurveKind.Magnitude), signalTransfer: input));
        return new([measurement], measurement.Definition.Id);
    }
    [Fact] public async Task SaveReopenAndSaveAsPreserveSpectraCalibrationAndDerivedFrf()
    {
        var source = Project(); var store = new ProjectStore(); var path = PathFor("input.mtproj"); await store.SaveFileAsync(path, source);
        var read = await store.ReadFileAsync(path); var transfer = read.SelectedMeasurement.Data.SignalTransfer!;
        Assert.Equal(source.SelectedMeasurement.Data.SignalTransfer!.Spectrum.Fingerprint, transfer.Spectrum.Fingerprint);
        Assert.Equal(source.Frf!.Samples, read.Frf!.Samples); Assert.Equal(source.SelectedMeasurement.Data.SignalTransfer.Spectrum.Bins, transfer.Spectrum.Bins);
        await store.SaveFileAsync(PathFor("copy.mtproj"), read); Assert.NotNull((await store.ReadFileAsync(PathFor("copy.mtproj"))).SelectedMeasurement.Data.SignalTransfer);
        var export = ModalTesting.Storage.Exports.ResultExport.Prepare(read, new(ModalTesting.Storage.Exports.ExportSource.ImportedFrf, ModalTesting.Storage.Exports.ExportContent.Curve, ModalTesting.Storage.Exports.ExportFormat.Csv));
        await new ModalTesting.Storage.Exports.ResultExportWriter().WriteFileAsync(PathFor("h1.csv"), export);
        var csv = await File.ReadAllTextAsync(PathFor("h1.csv")); Assert.Contains("ContinuousH1", csv); Assert.Contains(SignalTransferInput.Conversion, csv);
    }
    [Theory] [InlineData("fingerprint")] [InlineData("calibration")] [InlineData("frf")] [InlineData("version")]
    public async Task RejectsInconsistentSourceOrDowngrade(string mutation)
    {
        var path = PathFor("invalid.mtproj"); var store = new ProjectStore(); await store.SaveFileAsync(path, Project());
        var root = JsonNode.Parse(await File.ReadAllTextAsync(path))!; var m = root["measurements"]![0]!; var t = m["signalTransfer"]!;
        if (mutation == "fingerprint") t["fingerprint"] = new string('0', 64);
        if (mutation == "calibration") t["source"]!["options"]!["calibrations"]!["channels"]![2]!["sensitivity"] = 50;
        if (mutation == "frf") m["frf"]!["samples"]![0]!["real"] = 100;
        if (mutation == "version") root["version"] = 14;
        await File.WriteAllTextAsync(path, root.ToJsonString()); await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(path));
    }
    private async Task<List<Dictionary<string, string>>> Export(ModalProject project, ResultExportRequest request)
    {
        var path = PathFor(Guid.NewGuid() + ".csv");
        await new ResultExportWriter().WriteFileAsync(path, ResultExport.Prepare(project, request));
        return ExportCsv.Read(await File.ReadAllTextAsync(path));
    }
    [Fact] public async Task DerivedFrfCsvPreservesMeasuredCoherenceAtEachFrequency()
    {
        var project = Project();
        var rows = await Export(project, new(ExportSource.ImportedFrf, ExportContent.Curve, ExportFormat.Csv, MinimumHz: 95, MaximumHz: 130));
        var bins = project.SelectedMeasurement.Data.SignalTransfer!.Spectrum.Bins.ToDictionary(b => b.FrequencyHz);
        Assert.Equal(36, rows.Count);
        Assert.All(rows, row =>
        {
            var frequency = row.Number("frequency_hz");
            Assert.Equal(bins[frequency].Coherence, row.Number("coherence"));
            Assert.Equal("m/N", row["response_unit"]);
            Assert.Equal(SignalTransferInput.Conversion, row["conversion"]);
            Assert.Equal(SignalTransferFixture.Receptance(frequency).Real, row.Number("real"), 12);
        });
    }
    [Fact] public async Task OriginalSignalH1ExportsFullSpectrumWithGapsAndCorrectUnits()
    {
        var project = Project(); var transfer = project.SelectedMeasurement.Data.SignalTransfer!;
        var unit = FrfUnit.All.Single(u => u.Quantity == FrfQuantity.AccelerationPerForce && u.ScaleToSi == 1);
        var rows = await Export(project, new(ExportSource.SignalH1, ExportContent.Curve, ExportFormat.Csv, unit));
        Assert.Equal(transfer.Spectrum.Bins.Count, rows.Count);
        Assert.All(rows, row => { Assert.Equal("", row["conversion"]); Assert.Equal(unit.Symbol, row["response_unit"]); Assert.Equal(transfer.Spectrum.Fingerprint, row["input_fingerprint"]); });
        Assert.Equal("", rows[0]["real"]); Assert.Equal("", rows[0]["coherence"]);
        Assert.Equal(SignalTransferFixture.Accelerance(120).Imaginary, rows[120].Number("imaginary"), 12);
        Assert.Equal(1d, rows[120].Number("coherence"), 12);
        Assert.Throws<ArgumentException>(() => ResultExport.Prepare(project, new(ExportSource.SignalH1, ExportContent.Curve, ExportFormat.Frf)));
        Assert.Throws<ArgumentException>(() => ResultExport.Prepare(project, new(ExportSource.SignalH1, ExportContent.Curve, ExportFormat.Csv, FrfUnit.MetresPerNewton)));
    }
    [Fact] public async Task FrfWithoutRecordedSourceCannotAcquireInventedCoherence()
    {
        var source = Project(); var measurement = new Measurement(source.SelectedMeasurement.Definition, new(source.Frf, view: source.SelectedMeasurement.Data.View));
        var project = new ModalProject([measurement], measurement.Definition.Id);
        var rows = await Export(project, new(ExportSource.ImportedFrf, ExportContent.Curve, ExportFormat.Csv));
        Assert.All(rows, row => Assert.Equal("", row["coherence"]));
        Assert.Throws<ArgumentException>(() => ResultExport.Prepare(project, new(ExportSource.SignalH1, ExportContent.Curve, ExportFormat.Csv)));
    }
    [Fact] public void OriginalH1ReportPlotsAcceleranceAndStatesNoDisplacementConversion()
    {
        var project = Project(); var report = AnalysisReport.Prepare(project, ExportSource.SignalH1, "test", "test", "test");
        var chart = report.Charts.Single(c => c.Title.EndsWith(AnalysisReport.SourceLabel(ExportSource.SignalH1)));
        Assert.Equal(SignalTransferFixture.Accelerance(120).Magnitude, chart.Traces[0].Values[120]);
        Assert.Contains(report.Fields, f => f.Value.Contains("未转换为位移/力"));
    }
    public void Dispose() => Directory.Delete(directory, true);
}
