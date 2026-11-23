using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class RepeatabilityStudyTests
{
    [Fact]
    public void FrozenCohortHasSeparateSeedsAndExplicitZeroTruthControls()
    {
        Assert.Equal(20, RepeatabilityCase.All.Count);
        var seeds = RepeatabilityCase.All.SelectMany(c => Enumerable.Range(0, 12).SelectMany(r => new[] { c.Seed(r), c.Seed(r) + 1000000 })).ToArray();
        Assert.Equal(480, seeds.Distinct().Count());
        Assert.All(RepeatabilityCase.All.Where(c => c.Name is "pure-noise" or "coherent-control"), c => Assert.Empty(c.Truth));
        Assert.All(RepeatabilityCase.All, c => Assert.All(c.WeakTruthIndices, i => Assert.InRange(i, 0, c.Truth.Length - 1)));
    }
    [Theory]
    [InlineData(0)] [InlineData(18)]
    public async Task SameSeedReproducesSpectrumWhileIndependentRecordDiffers(int group)
    {
        var c = RepeatabilityCase.All[group];
        var a = await c.CreateAsync(777007); var b = await c.CreateAsync(777007); var independent = await c.CreateAsync(1777007);
        Assert.Equal(a.Spectrum.Bins.Select(b => b.Density), b.Spectrum.Bins.Select(b => b.Density));
        Assert.NotEqual(a.Spectrum.Source.SampleFingerprint, independent.Spectrum.Source.SampleFingerprint);
        Assert.False(a.Spectrum.Bins.Select(b => b.Density).SequenceEqual(independent.Spectrum.Bins.Select(b => b.Density)));
        Assert.Equal(group == 18 ? 8 : 64, a.Spectrum.Source.AverageCount); Assert.Equal(0, a.Spectrum.Source.Options.OverlapPercent);
    }
    [Fact]
    public void AmbiguityDoesNotEraseExtraOrMissingCandidatesOrUseDampingToChooseIdentity()
    {
        EvaluationPole[] truth = [new(100, .01), new(200, .02)];
        var score = RepeatabilityScoring.Evaluate(truth, [new(99.8, .15), new(100.2, .01), new(350, .03)]);
        Assert.Equal(1, score.Selection.Missed); Assert.Equal(2, score.Selection.Extra); Assert.Equal([0], score.AmbiguousTruthIndices);
        var shared = RepeatabilityScoring.Evaluate([new(100, .01), new(101, .1)], [new(100.5, .01)]);
        Assert.Equal([0, 1], shared.AmbiguousTruthIndices); Assert.Equal(1, shared.Selection.Missed);
    }
    [Fact]
    public void PreciseFrequencyWithVeryWrongDampingRemainsInParameterEvaluation()
    {
        var score = RepeatabilityScoring.Evaluate([new(100, .01)], [new(100.1, .04)]);
        Assert.Empty(score.AmbiguousTruthIndices); Assert.Equal(0, score.Selection.Missed);
        Assert.Equal(3, score.Selection.Matches.Single().DampingRelativeError, 12);
        Assert.Equal(2, RepeatabilityScoring.Evaluate([], [new(70, .01), new(183, .012)]).Selection.Extra);
    }
}
