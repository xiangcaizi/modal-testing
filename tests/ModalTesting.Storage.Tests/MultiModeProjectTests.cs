using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Storage.Tests;

public sealed class MultiModeProjectTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"multi-{Guid.NewGuid():N}.mtproj");
    private readonly ProjectStore store = new();
    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task BothSourcesRestoreParametersCurvesErrorsWarningsAndIdentity(bool spectral)
    {
        var original = AnalyticSpectrum.MultiProject(spectral); await store.SaveFileAsync(path, original);
        var copy = await store.ReadFileAsync(path); var result = Assert.IsType<MultiModeAnalysis>(copy.MultiMode);
        Assert.Equal(original.MultiMode!.Fit.Modes, result.Fit.Modes); Assert.Equal(original.MultiMode.Fit.Samples, result.Fit.Samples);
        Assert.Equal(original.MultiMode.Fit.ResidualSamples, result.Fit.ResidualSamples); Assert.Equal(original.MultiMode.Fit.RelativeError, result.Fit.RelativeError);
        Assert.Equal(original.MultiMode.SourceFingerprint, result.SourceFingerprint); Assert.Equal(original.MultiMode.Fit.Warnings, result.Fit.Warnings);
        if (spectral) { Assert.Same(copy.Spectra, result.SpectralInput!.Spectrum); Assert.Same(result.SpectralInput.Response, result.Fit.Input); }
        else { Assert.Same(copy.Frf, result.Fit.Input); Assert.Null(result.SpectralInput); }
    }
    [Theory]
    [InlineData("version")] [InlineData("algorithm")] [InlineData("source")] [InlineData("conversion")]
    [InlineData("fingerprint")] [InlineData("missing-input")] [InlineData("density")] [InlineData("seed-order")]
    [InlineData("mode-count")] [InlineData("damping")] [InlineData("frequency")] [InlineData("zero-residue")]
    [InlineData("null-mode")] [InlineData("null-fit")] [InlineData("band")]
    public async Task InvalidOrStaleSpectralJointResultIsRejected(string defect)
    {
        await store.SaveFileAsync(path, AnalyticSpectrum.MultiProject(true)); var root = LegacyProjectJson.Parse(await File.ReadAllTextAsync(path))!;
        var multi = root["multiMode"]!; var fit = multi["fit"]!;
        switch (defect)
        {
            case "version": root["version"] = 5; break;
            case "algorithm": fit["algorithm"] = "future"; break;
            case "source": multi["source"] = "Unknown"; break;
            case "conversion": multi["conversion"] = "future"; break;
            case "fingerprint": multi["sourceFingerprint"] = "bad"; break;
            case "missing-input": root["spectral"]!["result"] = null; break;
            case "density": root["spectral"]!["result"]!["bins"]![120]!["response"] = 10000d; break;
            case "seed-order": fit["initialFrequencies"]![0] = 170; break;
            case "mode-count": fit["modes"]!.AsArray().RemoveAt(1); break;
            case "damping": fit["modes"]![0]!["dampingRatio"] = .5; break;
            case "frequency": fit["modes"]![0]!["frequencyHz"] = 170; break;
            case "zero-residue": fit["modes"]![0]!["staticCompliance"] = 0; break;
            case "null-mode": fit["modes"]![0] = null; break;
            case "null-fit": multi["fit"] = null; break;
            case "band": fit["minimumHz"] = 0; break;
        }
        await File.WriteAllTextAsync(path, root.ToJsonString()); await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(path));
    }
    [Fact]
    public async Task ChangedImportedInputIsRejected()
    {
        await store.SaveFileAsync(path, AnalyticSpectrum.MultiProject(false)); var root = LegacyProjectJson.Parse(await File.ReadAllTextAsync(path))!;
        root["frf"]!["samples"]![0]!["real"] = .01;
        await File.WriteAllTextAsync(path, root.ToJsonString()); await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(path));
    }
    [Fact]
    public async Task VersionFiveStillOpensWithoutInventingJointResult()
    {
        var p = AnalyticSpectrum.MultiProject(false); await store.SaveFileAsync(path, new(p.Frf, null, null, p.View, null));
        var root = LegacyProjectJson.Parse(await File.ReadAllTextAsync(path))!; root["version"] = 5; root.AsObject().Remove("multiMode");
        await File.WriteAllTextAsync(path, root.ToJsonString()); var copy = await store.ReadFileAsync(path);
        Assert.NotNull(copy.Frf); Assert.Null(copy.MultiMode);
    }
    public void Dispose() { if (File.Exists(path)) File.Delete(path); }
}
