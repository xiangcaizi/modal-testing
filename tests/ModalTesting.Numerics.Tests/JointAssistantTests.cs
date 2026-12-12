using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Formats;
using Xunit.Abstractions;

namespace ModalTesting.Numerics.Tests;

public sealed class JointAssistantTests(ITestOutputHelper output)
{
    private static async Task<FrequencyResponse> Fixture(string name) =>
        (await new FrfReader().ReadFileAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", name))).ResolveUnit();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EmptyTrimmedBandBecomesAFailedTrialWithoutLosingTheBaseline(bool highCluster)
    {
        var baseline = ModalTesting.TestSupport.AnalyticSpectrum.GappedMultiFit(highCluster);
        var result = await new JointFitAssistant().AssessAsync(baseline);
        Assert.Same(baseline, result.Baseline);
        Assert.InRange(result.Baseline.RelativeError, 0, 1e-12);
        Assert.Equal(4, result.Trials.Count);
        var failedKind = highCluster ? JointTrialKind.TrimHigh : JointTrialKind.TrimLow;
        var failed = Assert.Single(result.Trials, t => t.Kind == failedKind);
        Assert.Null(failed.Fit);
        Assert.Contains("频点", failed.Failure);
        Assert.False(result.IsStable);
        Assert.Contains(result.Trials, t => t.Fit is not null);
    }

    [Theory]
    [InlineData("overlapping-modes.frf", 2)] [InlineData("joint-noisy.frf", 2)] [InlineData("joint-four.frf", 4)]
    public async Task AutomaticallyFindsFitsAndChecksIndependentFixturesWithoutTruthSeeds(string file, int count)
    {
        var input = await Fixture(file); var result = await new JointFitAssistant().AnalyzeAsync(input, 350, 650);
        var truth = count == 2 ? new[] { 480d, 520 } : new[] { 400d, 460, 525, 590 };
        Assert.Equal(count, result.Baseline.Modes.Count); Assert.True(result.AutomaticSeeds);
        Assert.True(result.IsStable, string.Join(";", result.Metrics.Select(m => m.Detail)));
        Assert.All(result.Trials, t => Assert.Same(input, t.Fit!.Input));
        for (var i = 0; i < count; i++) Assert.InRange(Math.Abs(result.Baseline.Modes[i].FrequencyHz - truth[i]), 0, .1);
        Assert.InRange(result.Baseline.RelativeError, 0, .02);
        output.WriteLine($"{file}: seeds={string.Join(",", result.Baseline.InitialFrequencies)}; modes={string.Join(",", result.Baseline.Modes.Select(m => m.FrequencyHz))}; error={result.Baseline.RelativeErrorPercent:G8}%; stable={result.IsStable}");
    }
    [Theory] [InlineData("joint-close.frf")] [InlineData("isolated-mode-clean.frf")]
    public async Task UnresolvedOrSinglePeakDoesNotInventSecondMode(string file)
    {
        var input = await Fixture(file);
        var error = Assert.Throws<ArgumentException>(() => new ModalCandidateFinder().Find(input, 350, 650));
        Assert.Contains("未分辨", error.Message);
    }
    [Fact]
    public async Task ManualOverlappingModesCanStillBeCheckedWithoutClearingQualityWarnings()
    {
        var input = await Fixture("joint-close.frf"); var fit = new JointModeFitter().Fit(input, 350, 650, [495, 509]);
        var result = await new JointFitAssistant().AssessAsync(fit);
        Assert.True(result.IsStable); Assert.False(result.AutomaticSeeds); Assert.Contains(fit.Warnings, w => w.Contains("重叠"));
    }
    [Fact]
    public async Task NormalizedCandidatesAreScaleInvariantAndCancellationPropagates()
    {
        var input = await Fixture("joint-noisy.frf"); var finder = new ModalCandidateFinder(); var original = finder.Find(input, 350, 650);
        foreach (var scale in new[] { 1e-80, 1e80 })
            Assert.Equal(original, finder.Find(new(input.Samples.Select(s => new FrfSample(s.FrequencyHz, s.Value * scale)), FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, "scaled"), 350, 650));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new JointFitAssistant().AnalyzeAsync(input, 350, 650, new(true)));
    }
    [Theory] [InlineData("flat")] [InlineData("spike")] [InlineData("noise")] [InlineData("many")]
    public void InvalidPeakFamiliesDoNotProduceAConfidentRecommendation(string family)
    {
        var random = new Random(756); var samples = Enumerable.Range(0, 601).Select(i =>
        {
            var y = family switch {
                "flat" => 1d, "spike" => i == 200 || i == 400 ? 1d : 0,
                "noise" => random.NextDouble(),
                _ => Enumerable.Range(1, 5).Sum(k => Math.Exp(-Math.Pow((i - 100 * k) / 8d, 2))) };
            return new FrfSample(350 + i * .5, new Complex(y, 0));
        });
        var input = new FrequencyResponse(samples, FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, family);
        Assert.Throws<ArgumentException>(() => new ModalCandidateFinder().Find(input, 350, 650));
    }
    [Fact]
    public void WeakModeOrTruncatedPeakDoesNotInventResolvableCandidates()
    {
        foreach (var weak in new[] { true, false })
        {
            var samples = Enumerable.Range(0, 601).Select(i =>
            {
                var f = 350 + i * .5; var w = 2 * Math.PI * f;
                var value = Complex.Zero;
                foreach (var (fn, weight) in new[] { (480d, 1d), (weak ? 520d : 680d, weak ? 1e-5 : 1d) })
                    value += weight / new Complex(2 * (Math.Pow(2 * Math.PI * fn, 2) - w * w), .08 * 2 * Math.PI * fn * w);
                return new FrfSample(f, value);
            });
            Assert.Throws<ArgumentException>(() => new ModalCandidateFinder().Find(new(samples, FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, "weak-or-edge"), 350, 650));
        }
    }
    [Fact]
    public async Task ThreeModesOnNonuniformGridAreFoundWithoutExactSeeds()
    {
        var truth = new[] { 440d, 500, 560 };
        var samples = Enumerable.Range(0, 601).Select(i =>
        {
            var f = 350 + 300 * Math.Pow(i / 600d, 1.1); var w = 2 * Math.PI * f;
            var h = truth.Select((fn, j) => (j == 1 ? -1 : 1) / new Complex(2 * (Math.Pow(2 * Math.PI * fn, 2) - w * w), .08 * 2 * Math.PI * fn * w)).Aggregate(Complex.Zero, (a, b) => a + b);
            return new FrfSample(f, h);
        });
        var result = await new JointFitAssistant().AnalyzeAsync(new(samples, FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, "three-nonuniform"), 350, 650);
        Assert.Equal(3, result.Baseline.Modes.Count); Assert.True(result.IsStable);
        for (var i = 0; i < 3; i++) Assert.InRange(Math.Abs(result.Baseline.Modes[i].FrequencyHz - truth[i]), 0, .001);
    }
}
