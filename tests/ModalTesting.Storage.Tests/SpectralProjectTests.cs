using System.Numerics;
using System.Text.Json.Nodes;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Storage.Projects;

namespace ModalTesting.Storage.Tests;

public sealed class SpectralProjectTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-spectra-store-").FullName;
    private string FilePath => Path.Combine(directory, "spectra.mtproj");
    private readonly ProjectStore store = new();
    private static ModalProject Project()
    {
        var settings = new AcquisitionSettings(1024, 256, 16, 20, AcquisitionSettings.Default.Force, AcquisitionSettings.Default.Response);
        var samples = new VoltageSample[256]; samples[16] = new(.4, .8);
        var record = new ImpactRecord(Guid.NewGuid(), DateTimeOffset.UtcNow, CaptureOrigin.Simulation, "fixture", settings, 0, samples);
        var session = new AcquisitionSession(settings, new[] { new ImpactEntry(record, ImpactDecision.Accepted, "") });
        // Exact one-sided spectra of the calibrated impulse pair, rectangular window without detrending.
        var densities = Enumerable.Range(0, 129).Select(k =>
        {
            var factor = (k is 0 or 128 ? 1 : 2) / (1024d * 256);
            return new SpectralDensity(1600 * factor, 6400 * factor, new Complex(3200 * factor, 0));
        });
        var options = new SpectralOptions(SpectralWindow.Rectangular, false);
        return new(null, null, null, null, null, session, options, new SpectralAnalysis(session, options, densities));
    }

    [Fact]
    public async Task SpectraOptionsProvenanceAndNullCoherenceRoundTrip()
    {
        var project = Project(); await store.SaveFileAsync(FilePath, project);
        var copy = await store.ReadFileAsync(FilePath);
        Assert.Equal(project.SpectralOptions, copy.SpectralOptions); Assert.Equal(project.Spectra!.Bins, copy.Spectra!.Bins);
        Assert.Equal(project.Spectra.RecordIds, copy.Spectra.RecordIds); Assert.Equal(project.Spectra.InputFingerprint, copy.Spectra.InputFingerprint);
        Assert.True(copy.Spectra.Matches(copy.Acquisition!)); Assert.All(copy.Spectra.Bins, bin => Assert.Null(bin.Coherence));
    }

    [Fact]
    public async Task VersionTwoRawRecordsOpenWithoutInventingComputedResults()
    {
        await store.SaveFileAsync(FilePath, Project());
        var root = LegacyProjectJson.Parse(await File.ReadAllTextAsync(FilePath))!;
        root["version"] = 2; root.AsObject().Remove("spectral"); await File.WriteAllTextAsync(FilePath, root.ToJsonString());
        var project = await store.ReadFileAsync(FilePath);
        Assert.Null(project.Spectra); Assert.Equal(SpectralOptions.Default, project.SpectralOptions); Assert.Single(project.Acquisition!.Entries);
        await store.SaveFileAsync(FilePath, project); Assert.Equal(ProjectStore.FormatVersion, (int)JsonNode.Parse(await File.ReadAllTextAsync(FilePath))!["version"]!);
    }

    [Fact]
    public async Task VersionThreeSpectraKeepTheirOriginalFingerprintAndValues()
    {
        var original = Project(); await store.SaveFileAsync(FilePath, original);
        var root = LegacyProjectJson.Parse(await File.ReadAllTextAsync(FilePath))!;
        root["version"] = 3; root.AsObject().Remove("rawVoltage");
        await File.WriteAllTextAsync(FilePath, root.ToJsonString());
        var restored = await store.ReadFileAsync(FilePath);
        Assert.Equal(original.Spectra!.InputFingerprint, restored.Spectra!.InputFingerprint);
        Assert.Equal(original.Spectra.Bins, restored.Spectra.Bins); Assert.Null(restored.VoltageRecord);
    }

    [Theory]
    [InlineData("algorithm")] [InlineData("id")] [InlineData("review")] [InlineData("length")] [InlineData("negative")]
    [InlineData("cross")] [InlineData("window")] [InlineData("old-version")] [InlineData("null-bin")]
    [InlineData("missing-density")] [InlineData("missing-option")] [InlineData("raw-change")] [InlineData("option-change")]
    public async Task InconsistentOrCorruptSpectraAreRejected(string defect)
    {
        await store.SaveFileAsync(FilePath, Project()); var root = LegacyProjectJson.Parse(await File.ReadAllTextAsync(FilePath))!;
        var spectral = root["spectral"]!; var result = spectral["result"]!;
        switch (defect)
        {
            case "algorithm": result["algorithm"] = "future"; break;
            case "id": result["recordIds"]![0] = Guid.NewGuid(); break;
            case "review": root["acquisition"]!["records"]![0]!["decision"] = "Pending"; break;
            case "length": result["bins"]!.AsArray().RemoveAt(0); break;
            case "negative": result["bins"]![0]!["force"] = -1; break;
            case "cross": result["bins"]![0]!["crossReal"] = 10000; break;
            case "window": spectral["window"] = "Future"; break;
            case "old-version": root["version"] = 2; break;
            case "null-bin": result["bins"]![0] = null; break;
            case "missing-density": result["bins"]![0]!.AsObject().Remove("force"); break;
            case "missing-option": spectral.AsObject().Remove("removePreTriggerMean"); break;
            case "raw-change": root["acquisition"]!["records"]![0]!["samples"]![20]!["responseVolts"] = .1; break;
            case "option-change": spectral["removePreTriggerMean"] = true; break;
        }
        await File.WriteAllTextAsync(FilePath, root.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(FilePath));
    }
    public void Dispose() { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
}
