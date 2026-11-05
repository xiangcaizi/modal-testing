using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Storage.Projects;
using ModalTesting.Storage.Exports;
using ModalTesting.TestSupport;

namespace ModalTesting.Storage.Tests;
public sealed class SharedModalStoreTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("shared-store-").FullName;
    private string PathName => Path.Combine(directory, "project.mtproj");
    private readonly ProjectStore store = new();
    private static ModalProject Project(bool spectral = false)
    { var items = SharedModalFixture.Create(spectral: spectral); return new(items, items[3].Definition.Id, sharedModal: SharedModalFixture.Exact(items, spectral)); }
    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task SharedParametersRestoreAgainstEveryOriginalInputAndExportWithIdentity(bool spectral)
    {
        var project = Project(spectral); await store.SaveFileAsync(PathName, project); var copy = await store.ReadFileAsync(PathName);
        var before = project.SharedModal!; var after = copy.SharedModal!;
        Assert.Equal(project.SelectedMeasurementId, copy.SelectedMeasurementId); Assert.Equal(before.Input.Fingerprint, after.Input.Fingerprint);
        Assert.Equal(before.Modes, after.Modes); Assert.True(after.Input.Matches(copy.Measurements));
        for (var j = 0; j < 2; j++) Assert.Equal(before.Shapes[j].Components, after.Shapes[j].Components);
        foreach (var content in new[] { ExportContent.Parameters, ExportContent.Shapes, ExportContent.Comparison })
        {
            var path = Path.Combine(directory, content + ".csv");
            await new ResultExportWriter().WriteFileAsync(path, ResultExport.Prepare(copy, new(ExportSource.SharedModes, content, ExportFormat.Csv)));
            var rows = ExportCsv.Read(await File.ReadAllTextAsync(path));
            Assert.Equal(content == ExportContent.Parameters ? 2 : content == ExportContent.Shapes ? 10 : after.Channels.Sum(c => c.Samples.Count), rows.Count);
            Assert.All(rows, r => Assert.Equal(after.Input.Fingerprint, r["input_fingerprint"]));
            if (content == ExportContent.Shapes)
            {
                Assert.Equal(1, rows[4].Number("relative_component")); Assert.True(rows[4].Number("coefficient_m_per_n") < 0);
                Assert.Equal(copy.Measurements[2].Definition.Id.ToString("D"), rows[4]["measurement_id"]);
            }
            if (content == ExportContent.Comparison) Assert.All(rows, r => Assert.InRange(Math.Abs(r.Number("measured_real_m_per_n") - r.Number("fitted_real_m_per_n") - r.Number("residual_real_m_per_n")), 0, 1e-18));
        }
    }
    [Theory]
    [InlineData("fingerprint")] [InlineData("geometry")] [InlineData("input")] [InlineData("orphan")]
    [InlineData("order")] [InlineData("duplicate")] [InlineData("algorithm")] [InlineData("normalization")]
    [InlineData("unconfirmed")] [InlineData("coefficient-count")] [InlineData("frequency")] [InlineData("damping")] [InlineData("version8")]
    public async Task CorruptOrStaleSharedResultsAreRejected(string defect)
    {
        await store.SaveFileAsync(PathName, Project()); var json = JsonNode.Parse(await File.ReadAllTextAsync(PathName))!; var shared = json["sharedModal"]!;
        switch (defect)
        {
            case "fingerprint": shared["inputFingerprint"] = "invalid"; break;
            case "geometry": json["measurements"]![0]!["response"]!["xMetres"] = .7; break;
            case "input": json["measurements"]![0]!["frf"]!["samples"]![100]!["real"] = 1.0; break;
            case "orphan": shared["measurementIds"]![0] = Guid.NewGuid(); shared["channels"]![0]!["measurementId"] = shared["measurementIds"]![0]!.DeepClone(); break;
            case "order": shared["channels"]![0]!["measurementId"] = shared["measurementIds"]![1]!.DeepClone(); break;
            case "duplicate": shared["measurementIds"]![0] = shared["measurementIds"]![1]!.DeepClone(); break;
            case "algorithm": shared["algorithm"] = "other"; break;
            case "normalization": shared["normalization"] = "other"; break;
            case "unconfirmed": shared["referenceConfirmed"] = false; break;
            case "coefficient-count": shared["channels"]![0]!["coefficients"]!.AsArray().RemoveAt(0); break;
            case "frequency": shared["modes"]![0]!["frequencyHz"] = 400; break;
            case "damping": shared["modes"]![0]!["dampingRatio"] = 0; break;
            case "version8": json["version"] = 8; break;
        }
        await File.WriteAllTextAsync(PathName, json.ToJsonString()); await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(PathName));
    }
    [Fact]
    public async Task PreviousCollectionVersionLoadsWithoutInventingSharedResult()
    {
        var p = Project(); await store.SaveFileAsync(PathName, new(p.Measurements, p.SelectedMeasurementId));
        var json = JsonNode.Parse(await File.ReadAllTextAsync(PathName))!; json["version"] = 8; json.AsObject().Remove("sharedModal");
        await File.WriteAllTextAsync(PathName, json.ToJsonString()); var copy = await store.ReadFileAsync(PathName);
        Assert.Equal(5, copy.Measurements.Count); Assert.Null(copy.SharedModal);
    }
    [Fact]
    public void SharedExportsRejectAmbiguousFormatsUnitsAndDraftRanges()
    {
        var p = Project();
        foreach (var request in new ResultExportRequest[] { new(ExportSource.SharedModes, ExportContent.Curve, ExportFormat.Frf), new(ExportSource.SharedModes, ExportContent.Stability, ExportFormat.Csv),
            new(ExportSource.SharedModes, ExportContent.Shapes, ExportFormat.Csv, MinimumHz: 100), new(ExportSource.ImportedFrf, ExportContent.Shapes, ExportFormat.Csv) })
            Assert.Throws<ArgumentException>(() => ResultExport.Prepare(p, request));
    }
    public void Dispose() { Directory.Delete(directory, true); }
}
