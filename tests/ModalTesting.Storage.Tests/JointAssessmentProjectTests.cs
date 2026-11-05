using System.Text.Json.Nodes;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Storage.Tests;

public sealed class JointAssessmentProjectTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"assessment-{Guid.NewGuid():N}.mtproj");
    private readonly ProjectStore store = new();
    [Theory] [InlineData(false, false)] [InlineData(true, false)] [InlineData(true, true)]
    public async Task AssessmentRoundTripRecomputesMetricsAndPreservesFailures(bool spectral, bool failed)
    {
        var project = AnalyticSpectrum.AssessedProject(spectral, failed); await store.SaveFileAsync(path, project);
        var result = (await store.ReadFileAsync(path)).MultiMode!;
        Assert.Equal(project.MultiMode!.Assessment!.Metrics, result.Assessment!.Metrics);
        Assert.Equal(!failed, result.Assessment.IsStable); Assert.True(result.Assessment.AutomaticSeeds);
        Assert.Same(result.Fit, result.Assessment.Baseline);
        Assert.All(result.Assessment.Trials.Where(t => t.Fit is not null), t => Assert.Same(result.Fit.Input, t.Fit!.Input));
        var json = await File.ReadAllTextAsync(path); Assert.DoesNotContain("frequencyChangePercent", json);
    }
    [Theory]
    [InlineData("version")] [InlineData("algorithm")] [InlineData("candidate")] [InlineData("count")]
    [InlineData("kind")] [InlineData("order")] [InlineData("band")] [InlineData("seed")] [InlineData("null-trial")]
    [InlineData("null-trials")] [InlineData("no-outcome")] [InlineData("both-outcomes")] [InlineData("fit-algorithm")]
    public async Task CorruptOrStaleAssessmentIsRejected(string defect)
    {
        await store.SaveFileAsync(path, AnalyticSpectrum.AssessedProject(false)); var root = LegacyProjectJson.Parse(await File.ReadAllTextAsync(path))!;
        var assessment = root["multiMode"]!["assessment"]!; var trials = assessment["trials"]!;
        switch (defect)
        {
            case "version": root["version"] = 6; break;
            case "algorithm": assessment["algorithm"] = "future"; break;
            case "candidate": assessment["candidateAlgorithm"] = "future"; break;
            case "count": trials.AsArray().RemoveAt(3); break;
            case "kind": trials[0]!["kind"] = "Unknown"; break;
            case "order": trials[0]!["kind"] = "HigherSeeds"; break;
            case "band": trials[0]!["fit"]!["minimumHz"] = 101; break;
            case "seed": trials[0]!["fit"]!["initialFrequencies"]![0] = 119.5; break;
            case "null-trial": trials[0] = null; break;
            case "null-trials": assessment["trials"] = null; break;
            case "no-outcome": trials[0]!["fit"] = null; break;
            case "both-outcomes": trials[0]!["failure"] = "失败"; break;
            case "fit-algorithm": trials[0]!["fit"]!["algorithm"] = "future"; break;
        }
        await File.WriteAllTextAsync(path, root.ToJsonString()); await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(path));
    }
    [Fact]
    public async Task VersionSixStillOpensWithoutInventingAssessment()
    {
        await store.SaveFileAsync(path, AnalyticSpectrum.MultiProject(false)); var root = LegacyProjectJson.Parse(await File.ReadAllTextAsync(path))!;
        root["version"] = 6; root["multiMode"]!.AsObject().Remove("assessment"); await File.WriteAllTextAsync(path, root.ToJsonString());
        var result = await store.ReadFileAsync(path); Assert.NotNull(result.MultiMode); Assert.Null(result.MultiMode.Assessment);
    }
    public void Dispose() { if (File.Exists(path)) File.Delete(path); }
}
