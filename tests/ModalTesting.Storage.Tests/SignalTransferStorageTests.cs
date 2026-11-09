using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Projects;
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
    public void Dispose() => Directory.Delete(directory, true);
}
