using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;
public sealed class RefinementAdoptionTests
{
    [Fact]
    public async Task Frozen638003IncompleteImpactModelCannotBeAdoptedEvenWhenObjectiveDecreases()
    {
        // Frozen in repeatability-study.md before adoption was implemented.
        var input = await RepeatabilityCase.All[18].CreateAsync(638003);
        var scan = AdvancedModalIdentifier.Scan(input.Response, new(20, 400));
        var reviewed = AdvancedModalIdentifier.AssessSingleCandidates(scan, input, new(NoiseAssumptionsConfirmed: true));
        var baseline = AdvancedModalIdentifier.Reconstruct(reviewed, AdvancedModalIdentifier.Suggest(reviewed));
        Assert.Equal(2, baseline.Selected.Count);
        var result = SharedModalRefiner.RefineSingle(baseline, input, SharedRefinementWeighting.H1OutputNoise, true);
        var r = result.Refinement!;
        Assert.Equal(SharedRefinementStop.Boundary, r.Data.Stop);
        Assert.True(r.AfterWeightedError < r.BeforeWeightedError);
        var high = r.Data.Poles.MaxBy(p => p.FrequencyHz)!;
        // The expanded retry can leave the old 228 Hz frequency boundary; the incomplete model still must not be adopted.
        Assert.Equal(SharedModalRefinement.SingleExpandedAlgorithm, r.Data.Algorithm);
        Assert.Equal(.199, high.DampingRatio, 8);
        Assert.False(result.RefinementAdopted); Assert.False(result.CanAdoptRefinement);
        Assert.Null(result.AdoptedRefinement);
        Assert.Throws<ArgumentException>(() => result.WithRefinementAdoption(true, input));
        Assert.Equal(baseline.Samples, result.Samples);
    }
}
