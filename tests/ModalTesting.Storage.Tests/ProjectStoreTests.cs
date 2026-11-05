using System.Numerics;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Storage.Projects;

namespace ModalTesting.Storage.Tests;

public sealed class ProjectStoreTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-project-test-").FullName;
    private readonly ProjectStore store = new();
    private string PathFor(string name = "project.mtproj") => Path.Combine(directory, name);

    private static ModalProject Project()
    {
        var samples = Enumerable.Range(100, 21).Select(f => new FrfSample(f, new Complex(f * 0.03, -f * 0.1))).ToArray();
        var frf = new FrequencyResponse(samples, FrfUnit.MicrometresPerNewton, UnitOrigin.UserSelection, "missing/source.frf");
        var cmp = new ModalParameters(new[] { new ModalMode(110, .02, -2, -300, new[] { -.2, .3 }),
            new ModalMode(220, .04, null, null, new[] { 1d, -.4 }) }, new[] { 0d, 12d },
            CmpUnitSystem.Imperial, UnitOrigin.FileHeader, "missing/source.cmp");
        var fit = new SingleModeFitResult(frf, 100, 120, 110, .02, -2e-9, new Complex(1e-9, -3e-9),
            .12, .15, frf.Samples.Select(s => new FrfSample(s.FrequencyHz, s.Value * .9)), new[] { "测试质量提示" });
        return new ModalProject(frf, cmp, fit, new FrfViewState(105, 119, CurveKind.Imaginary), 2);
    }

    [Fact]
    public async Task RoundTripRetainsOriginalSiProvenanceFitAndDifferentDisplayBand()
    {
        var source = Project();
        await store.SaveFileAsync(PathFor(), source);
        var copy = await store.ReadFileAsync(PathFor());
        Assert.Equal(source.Frf!.OriginalSamples, copy.Frf!.OriginalSamples);
        Assert.Equal(source.Frf.Samples, copy.Frf.Samples);
        Assert.Equal(source.Frf.UnitOrigin, copy.Frf.UnitOrigin);
        Assert.Equal(source.Frf.SourceUnit, copy.Frf.SourceUnit);
        Assert.Equal(source.Frf.Source, copy.Frf.Source);
        Assert.Equal(source.Cmp!.OriginalLocations, copy.Cmp!.OriginalLocations);
        Assert.Equal(source.Cmp.LocationsMetres, copy.Cmp.LocationsMetres);
        Assert.Equal(source.Cmp.SourceUnit, copy.Cmp.SourceUnit);
        for (var i = 0; i < source.Cmp.Modes.Count; i++)
        {
            Assert.Equal(source.Cmp.OriginalModes[i].Mass, copy.Cmp.OriginalModes[i].Mass);
            Assert.Equal(source.Cmp.OriginalModes[i].Stiffness, copy.Cmp.OriginalModes[i].Stiffness);
            Assert.Equal(source.Cmp.Modes[i].Mass, copy.Cmp.Modes[i].Mass);
            Assert.Equal(source.Cmp.Modes[i].Stiffness, copy.Cmp.Modes[i].Stiffness);
            Assert.Equal(source.Cmp.Modes[i].Shape, copy.Cmp.Modes[i].Shape);
        }
        Assert.Equal(source.Fit!.FrequencyHz, copy.Fit!.FrequencyHz);
        Assert.Equal(source.Fit.DampingRatio, copy.Fit.DampingRatio);
        Assert.Equal(source.Fit.StaticCompliance, copy.Fit.StaticCompliance);
        Assert.Equal(source.Fit.Background, copy.Fit.Background);
        Assert.Equal(source.Fit.RelativeError, copy.Fit.RelativeError);
        Assert.Equal(source.Fit.VariationError, copy.Fit.VariationError);
        Assert.Equal(source.Fit.Samples, copy.Fit.Samples);
        Assert.Equal(source.Fit.ResidualSamples, copy.Fit.ResidualSamples);
        Assert.Equal(source.Fit.Warnings, copy.Fit.Warnings);
        Assert.Same(copy.Frf, copy.Fit.Input);
        Assert.Equal(source.View, copy.View);
        Assert.Equal(100, copy.Fit.MinimumFrequencyHz);
        Assert.Equal(2, copy.SelectedModeNumber);
        var json = JsonNode.Parse(await File.ReadAllTextAsync(PathFor()))!;
        Assert.Equal(ProjectStore.FormatVersion, (int)json["version"]!);
        Assert.Equal(SingleModeFitResult.Algorithm, (string?)json["measurements"]![0]!["fit"]!["algorithm"]);
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("frf")]
    [InlineData("cmp")]
    public async Task PartialAndEmptyProjectsRoundTrip(string kind)
    {
        var full = Project();
        var project = new ModalProject(kind == "frf" ? full.Frf : null, kind == "cmp" ? full.Cmp : null,
            null, kind == "frf" ? full.View : null, null);
        await store.SaveFileAsync(PathFor(), project);
        var copy = await store.ReadFileAsync(PathFor());
        Assert.Equal(project.Frf is null, copy.Frf is null);
        Assert.Equal(project.Cmp is null, copy.Cmp is null);
        Assert.Null(copy.Fit);
    }

    [Theory]
    [InlineData("version")]
    [InlineData("format")]
    [InlineData("algorithm")]
    [InlineData("unit")]
    [InlineData("origin")]
    [InlineData("missing")]
    [InlineData("null-sample")]
    [InlineData("null-mode")]
    [InlineData("shape")]
    [InlineData("range")]
    [InlineData("curve")]
    [InlineData("orphan-fit")]
    [InlineData("fit-frequency")]
    [InlineData("fit-samples")]
    [InlineData("mode-number")]
    [InlineData("unknown-field")]
    public async Task InvalidDocumentsAreRejected(string defect)
    {
        await store.SaveFileAsync(PathFor(), Project());
        var root = LegacyProjectJson.Parse(await File.ReadAllTextAsync(PathFor()))!;
        switch (defect)
        {
            case "version": root["version"] = 99; break;
            case "format": root["format"] = "another-app"; break;
            case "algorithm": root["fit"]!["algorithm"] = "future-v2"; break;
            case "unit": root["frf"]!["unit"] = "unknown"; break;
            case "origin": root["frf"]!["unitOrigin"] = 999; break;
            case "missing": root["frf"]!["samples"]![0]!.AsObject().Remove("frequencyHz"); break;
            case "null-sample": root["frf"]!["samples"]![0] = null; break;
            case "null-mode": root["cmp"]!["modes"]![0] = null; break;
            case "shape": root["cmp"]!["modes"]![0]!["shape"] = new JsonArray(); break;
            case "range": root["view"]!["minimumHz"] = 99; break;
            case "curve": root["view"]!["curve"] = "Unknown"; break;
            case "orphan-fit": root["frf"] = null; root["view"] = null; break;
            case "fit-frequency": root["fit"]!["frequencyHz"] = 1000; break;
            case "fit-samples": root["fit"]!["samples"]![0]!["frequencyHz"] = 99; break;
            case "mode-number": root["selectedModeNumber"] = 3; break;
            case "unknown-field": root["unexpected"] = true; break;
        }
        await File.WriteAllTextAsync(PathFor(), root.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(PathFor()));
    }

    [Fact]
    public async Task DuplicatePropertiesTruncationAndNonFiniteNumbersAreRejected()
    {
        await store.SaveFileAsync(PathFor(), Project());
        var json = await File.ReadAllTextAsync(PathFor());
        foreach (var broken in new[] { json.Replace($"\"version\": {ProjectStore.FormatVersion}", $"\"version\": {ProjectStore.FormatVersion}, \"version\": {ProjectStore.FormatVersion}"),
            json[..^10], json.Replace("\"frequencyHz\": 100", "\"frequencyHz\": 1e999") })
        {
            await File.WriteAllTextAsync(PathFor("bad.mtproj"), broken);
            await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(PathFor("bad.mtproj")));
        }
    }

    [Fact]
    public async Task SizeLimitAndCancellationAreEnforcedBeforeReplacingAnything()
    {
        await store.SaveFileAsync(PathFor(), Project());
        var previous = await File.ReadAllBytesAsync(PathFor());
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.SaveFileAsync(PathFor(), Project(), cancelled.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.ReadFileAsync(PathFor(), cancelled.Token));
        Assert.Equal(previous, await File.ReadAllBytesAsync(PathFor()));
        using (var big = File.Create(PathFor("large.mtproj"))) big.SetLength(ProjectStore.MaximumFileBytes + 1L);
        await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(PathFor("large.mtproj")));
        await Assert.ThrowsAsync<ArgumentException>(() => store.SaveFileAsync(PathFor("source.frf"), Project()));
        Assert.False(File.Exists(PathFor("source.frf")));
    }

    [Fact]
    public async Task SuccessfulReplacementAndFailedReplacementLeaveCompleteFiles()
    {
        await store.SaveFileAsync(PathFor(), Project());
        var empty = new ModalProject(null, null, null, null, null);
        await store.SaveFileAsync(PathFor(), empty);
        Assert.Null((await store.ReadFileAsync(PathFor())).Frf);
        var previous = await File.ReadAllBytesAsync(PathFor());
        using (var locked = new FileStream(PathFor(), FileMode.Open, FileAccess.Read, FileShare.None))
            await Assert.ThrowsAnyAsync<IOException>(() => store.SaveFileAsync(PathFor(), Project()));
        Assert.Equal(previous, await File.ReadAllBytesAsync(PathFor()));
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    public void Dispose()
    {
        foreach (var path in Directory.GetFiles(directory)) File.Delete(path);
        Directory.Delete(directory);
    }
}
