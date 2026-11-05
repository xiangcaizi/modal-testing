using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Storage.Tests;

public sealed class SpectralFitProjectTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-spectral-fit-").FullName;
    private string FilePath => Path.Combine(directory, "fit.mtproj");
    private readonly ProjectStore store = new();
    private static ModalProject Project()
    {
        var project = AnalyticSpectrum.CreateProject();
        return new(null, null, null, null, null, project.Acquisition, project.SpectralOptions, project.Spectra,
            spectralFit: AnalyticSpectrum.ExactFit(project.Spectra!));
    }

    [Fact]
    public async Task RoundTripRebindsFitToRestoredSpectrumAndRecreatesConvertedValuesAndResiduals()
    {
        var original = Project(); await store.SaveFileAsync(FilePath, original);
        var restored = await store.ReadFileAsync(FilePath); var result = Assert.IsType<SpectralModeFit>(restored.SpectralFit);
        Assert.Same(restored.Spectra, result.Input.Spectrum); Assert.Same(result.Input.Response, result.Fit.Input);
        Assert.Equal(original.SpectralFit!.Input.SourceFingerprint, result.Input.SourceFingerprint);
        Assert.Equal(original.SpectralFit.Input.Response.Samples, result.Input.Response.Samples);
        Assert.Equal(original.SpectralFit.Fit.Samples, result.Fit.Samples);
        Assert.Equal(original.SpectralFit.Fit.ResidualSamples, result.Fit.ResidualSamples);
        Assert.Equal(original.SpectralFit.Fit.FrequencyHz, result.Fit.FrequencyHz);
        Assert.Equal(original.SpectralFit.Fit.DampingRatio, result.Fit.DampingRatio); Assert.Null(restored.Frf);
    }

    [Fact]
    public async Task VersionFourRemainsReadableWithoutInventingFit()
    {
        await store.SaveFileAsync(FilePath, AnalyticSpectrum.CreateProject());
        var root = LegacyProjectJson.Parse(await File.ReadAllTextAsync(FilePath))!;
        root["version"] = 4; root.AsObject().Remove("spectralFit");
        await File.WriteAllTextAsync(FilePath, root.ToJsonString());
        var restored = await store.ReadFileAsync(FilePath);
        Assert.NotNull(restored.Spectra); Assert.Null(restored.SpectralFit);
    }

    [Theory]
    [InlineData("old-version")] [InlineData("conversion")] [InlineData("fingerprint")] [InlineData("missing-spectrum")]
    [InlineData("changed-density")] [InlineData("algorithm")] [InlineData("zero-band")] [InlineData("changed-sample-frequency")]
    [InlineData("outside-peak")] [InlineData("damping")] [InlineData("null-fit")] [InlineData("changed-band")]
    public async Task StaleOrCorruptFitIsRejected(string defect)
    {
        await store.SaveFileAsync(FilePath, Project()); var root = LegacyProjectJson.Parse(await File.ReadAllTextAsync(FilePath))!;
        var spectralFit = root["spectralFit"]!; var fit = spectralFit["fit"]!;
        switch (defect)
        {
            case "old-version": root["version"] = 4; break;
            case "conversion": spectralFit["conversion"] = "future"; break;
            case "fingerprint": spectralFit["sourceFingerprint"] = new string('0', 64); break;
            case "missing-spectrum": root["spectral"]!["result"] = null; break;
            // Remains a valid spectral density; the fit's source hash must detect it.
            case "changed-density": root["spectral"]!["result"]!["bins"]![120]!["response"] = 10000d; break;
            case "algorithm": fit["algorithm"] = "future"; break;
            case "zero-band": fit["minimumHz"] = 0; break;
            case "changed-sample-frequency": fit["samples"]![0]!["frequencyHz"] = 100.1; break;
            case "outside-peak": fit["frequencyHz"] = 150; break;
            case "damping": fit["dampingRatio"] = .5; break;
            case "null-fit": spectralFit["fit"] = null; break;
            case "changed-band": fit["minimumHz"] = 99.5; break;
        }
        await File.WriteAllTextAsync(FilePath, root.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(FilePath));
    }
    public void Dispose() { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
}
