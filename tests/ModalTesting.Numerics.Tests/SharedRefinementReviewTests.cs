using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;
public sealed class SharedRefinementReviewTests
{
    [Theory]
    [InlineData(7)]
    [InlineData(51)]
    [InlineData(913)]
    public void LocalImprovementIsReviewedWithoutChangingScanEvidence(int seed)
    {
        var scan=AdvancedModalIdentifier.ScanShared(NoisySharedFixture.Input(.003,seed));
        var baseline=AdvancedModalIdentifier.ReconstructShared(scan,AdvancedModalIdentifier.SuggestShared(scan));
        var result=SharedModalRefiner.Refine(baseline,SharedRefinementWeighting.H1OutputNoise,true);
        Assert.Same(baseline.Consistency,result.Consistency);Assert.Same(baseline.Scan,result.Scan);
        Assert.Equal(4,result.Refinement!.Review.Poles.Count);
        var near=result.Refinement.Review.Poles.Where(p=>p.BeforeHz is >140 and <160).ToArray();Assert.Equal(2,near.Length);
        Assert.All(near,p=>
        {
            Assert.True(p.Covered && p.BeforeResolved && p.AfterResolved);Assert.True(p.Rows>=9);
            var lowNoise=p.Channels[1];Assert.True(lowNoise.BeforeResidualToNoise>4);Assert.True(lowNoise.AfterResidualToNoise<1.5);
            Assert.False(lowNoise.ResidualIncreased);Assert.InRange(p.AfterHz,p.MinimumHz,p.MaximumHz);
        });
        Assert.Equal(AdvancedModalIdentifier.SuggestShared(baseline),AdvancedModalIdentifier.SuggestShared(result));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnavailableOrUnconfirmedNoiseNeverBecomesConditionalFit(bool missing)
    {
        var scan=AdvancedModalIdentifier.ScanShared(missing ? AdvancedSharedFixture.Input() : NoisySharedFixture.Input());
        var baseline=AdvancedModalIdentifier.ReconstructShared(scan,AdvancedModalIdentifier.SuggestShared(scan));
        var result=SharedModalRefiner.Refine(baseline,SharedRefinementWeighting.EqualChannel);
        Assert.All(result.Refinement!.Review.Poles,p=>Assert.NotEqual(RefinementReviewStatus.ConditionalFit,p.Status));
        if(missing)Assert.All(result.Refinement.Review.Poles.SelectMany(p=>p.Channels),c=>{Assert.Null(c.AfterResidualToNoise);Assert.Contains("缺少 H1",c.NoiseUnavailable);});
        else Assert.All(result.Refinement.Review.Poles,p=>Assert.Contains("未确认",p.Reason));
    }
    [Fact]
    public void PartialReconstructionRemainsFlaggedDespiteNumericalRefinement()
    {
        var scan=AdvancedModalIdentifier.ScanShared(NoisySharedFixture.Input());var key=AdvancedModalIdentifier.SuggestShared(scan).First();
        var baseline=AdvancedModalIdentifier.ReconstructShared(scan,[key]);
        var result=SharedModalRefiner.Refine(baseline,SharedRefinementWeighting.H1OutputNoise,true);
        var review=Assert.Single(result.Refinement!.Review.Poles);
        Assert.Equal(RefinementReviewStatus.NeedsReview,review.Status);Assert.Contains("整段误差",review.Reason);
    }
}
