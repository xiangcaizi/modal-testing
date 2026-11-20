using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;
public class SharedCandidateReviewTests
{
    [Theory]
    [InlineData(7)]
    [InlineData(51)]
    [InlineData(913)]
    public void LocalNoiseEvidenceCanRecommendWithoutHidingPoorOverallQuality(int seed)
    {
        var input = NoisySharedFixture.Input(.01, seed);
        var scan = AdvancedModalIdentifier.ScanShared(input, consistencyOptions: new(Review: new(NoiseAssumptionsConfirmed: true)));
        var keys = AdvancedModalIdentifier.SuggestShared(scan); // Never choose by truth.
        Assert.NotEmpty(keys);
        var candidates = scan.Scan.Poles.Where(p => keys.Contains(p.Key)).ToArray();
        Assert.All(candidates, p => Assert.Contains(NoisySharedFixture.Frequencies, f => Math.Abs(p.FrequencyHz / f - 1) < .01));
        var review = scan.Consistency!.Review!;
        Assert.Contains(review.Evidence, e => e.Status == SharedCandidateStatus.Recommended && !e.OverallQualityPassed);
        Assert.All(review.Evidence.Where(e => e.Status == SharedCandidateStatus.Recommended), e =>
        {
            Assert.True(e.StructuralConsecutive >= 2); Assert.True(e.RecommendationConsecutive >= 2);
            Assert.True(e.Channels.Count(c => c.NoiseSupported) >= 2); Assert.True(e.Resolved && e.BandCovered);
        });
        var strict = AdvancedModalIdentifier.AssessSharedConsistency(scan, new(Review: new()));
        Assert.Empty(AdvancedModalIdentifier.SuggestShared(strict));
        Assert.Contains(strict.Consistency!.Review!.Evidence, e => e.StructuralConsecutive >= 2 && e.Status == SharedCandidateStatus.NeedsReview);
        var reconstruction = AdvancedModalIdentifier.ReconstructShared(scan, keys); Assert.NotEmpty(reconstruction.Scan.Selected);
    }
    [Theory]
    [InlineData(7, false, 0)]
    [InlineData(51, false, 0)]
    [InlineData(913, false, 0)]
    [InlineData(7, true, 0)]
    [InlineData(51, true, 0)]
    [InlineData(913, true, 0)]
    [InlineData(7, false, 1e-8)]
    [InlineData(51, false, 1e-8)]
    [InlineData(913, false, 1e-8)]
    public void NoiseAndUnresolvedCoherentLineAreNotRecommended(int seed, bool sharedNoise, double line)
    {
        var items = NoisySharedFixture.Create(.003, seed, onlyNoise: true, narrowInterference: line, sharedNoise: sharedNoise);
        var scan = AdvancedModalIdentifier.ScanShared(new(items, new(20, 400, 4, 20), true), consistencyOptions: new(Review: new(NoiseAssumptionsConfirmed: true)));
        Assert.Empty(AdvancedModalIdentifier.SuggestShared(scan));
        if (line > 0) Assert.Contains(scan.Consistency!.Review!.Evidence, e => !e.Resolved);
    }
    [Fact]
    public void LegacyRuleAndMissingNoiseEvidenceRemainExplicit()
    {
        var input = AdvancedSharedFixture.Input(); var legacy = AdvancedModalIdentifier.ScanShared(input, consistencyOptions: new());
        Assert.Null(legacy.Consistency!.Review);
        var keys = AdvancedModalIdentifier.SuggestShared(legacy); Assert.Equal(6, keys.Count);
        var modern = AdvancedModalIdentifier.AssessSharedConsistency(legacy, new(Review: new()));
        Assert.Equal(keys, AdvancedModalIdentifier.SuggestShared(modern));
        var missing = AdvancedModalIdentifier.AssessSharedConsistency(legacy, new(Review: new(NoiseAssumptionsConfirmed: true)));
        Assert.Empty(AdvancedModalIdentifier.SuggestShared(missing));
        Assert.All(missing.Consistency!.Review!.Evidence.SelectMany(e => e.Channels), c => Assert.Contains("缺少 H1", c.NoiseUnavailable));
        Assert.Equal(keys, AdvancedModalIdentifier.SuggestShared(legacy));
    }
    [Fact]
    public void FailedOrderBreaksStructuralAndRecommendationChains()
    {
        var scan = AdvancedModalIdentifier.ScanShared(NoisySharedFixture.Input(), consistencyOptions: new(Review: new(NoiseAssumptionsConfirmed: true)));
        var s = scan.Consistency!;
        var broken = new SharedModalConsistency(scan.Input, scan.Scan, s.Options, s.Estimates.Select(e => e.Order == 18 ? new SharedOrderEstimate(e.Order, "受控失败", []) : e));
        Assert.All(broken.Review!.Evidence.Where(e => e.PoleKey.StartsWith("20:")), e => { Assert.Equal(0, e.StructuralConsecutive); Assert.Equal(0, e.RecommendationConsecutive); Assert.NotEqual(SharedCandidateStatus.Recommended, e.Status); });
    }
    [Theory]
    [InlineData(0,64,"全零")]
    [InlineData(.003,2,"少于 4")]
    public void ZeroVarianceAndInsufficientAveragesDoNotSupplyNoiseEvidence(double noise,int averages,string reason)
    {
        var items=NoisySharedFixture.Create(noise,averages:averages);
        var scan=AdvancedModalIdentifier.ScanShared(new(items,new(20,400,4,20),true),consistencyOptions:new(Review:new(NoiseAssumptionsConfirmed:true)));
        Assert.Empty(AdvancedModalIdentifier.SuggestShared(scan));
        Assert.All(scan.Consistency!.Review!.NoiseProfiles,p=>{Assert.Null(p.Values);Assert.Contains(reason,p.Reason);});
        Assert.All(scan.Consistency.Review.Evidence.SelectMany(e=>e.Channels),c=>{Assert.Null(c.ModalToNoiseRatio);Assert.Null(c.ResidualToNoiseRatio);Assert.False(c.NoiseSupported);});
    }
}
