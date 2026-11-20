using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;
public sealed class SingleRefinementTests
{
    private static (AdvancedModalResult, Measurement) Prepare(int seed = 7)
    {
        var m = NoisySharedFixture.Create(.001, seed)[1];
        var scan = AdvancedModalIdentifier.Scan(m.Data.Frf!, new(20,400,4,20));
        var keys = AdvancedModalIdentifier.Suggest(scan);
        return (AdvancedModalIdentifier.Reconstruct(scan, keys), m);
    }
    [Theory]
    [InlineData(7)] [InlineData(51)] [InlineData(913)]
    public void SingleResponseRefinesAllBlindlySelectedModesWithoutInventingOtherResponses(int seed)
    {
        var (baseline,m) = Prepare(seed); Assert.InRange(baseline.Selected.Count,4,8);
        var saved = baseline.Selected.ToArray();
        var result = SharedModalRefiner.RefineSingle(baseline,m.Data.SignalTransfer,SharedRefinementWeighting.H1OutputNoise,true);
        var refined = result.Refinement!;
        Assert.Equal(SharedModalRefinement.SingleAlgorithm,refined.Data.Algorithm);
        Assert.Single(refined.Samples); Assert.Single(refined.Data.Channels); Assert.Equal(1,refined.Review.RequiredResponses);
        Assert.Equal(saved,result.Selected); Assert.Equal(baseline.Samples,result.Samples);
        Assert.True(refined.AfterWeightedError <= refined.BeforeWeightedError);
        Assert.Equal(m.Data.SignalTransfer!.Spectrum.Fingerprint,refined.Data.NoiseSourceFingerprint);
        for(var i=0;i<4;i++) { var nearest=refined.Data.Poles.MinBy(p=>Math.Abs(p.FrequencyHz-NoisySharedFixture.Frequencies[i]))!; Assert.InRange(nearest.FrequencyHz,NoisySharedFixture.Frequencies[i]*.999,NoisySharedFixture.Frequencies[i]*1.001); Assert.InRange(nearest.DampingRatio,NoisySharedFixture.Damping[i]*.8,NoisySharedFixture.Damping[i]*1.2); }
        Assert.All(refined.Review.Poles,p=>Assert.Single(p.Channels));
        Assert.Contains(refined.Review.Poles,p=>p.Status==RefinementReviewStatus.ConditionalFit);
    }
    [Fact]
    public void MissingNoiseUsesOrdinaryFitButNeverClaimsNoiseValidation()
    {
        var (baseline,_) = Prepare();
        Assert.Throws<ArgumentException>(()=>SharedModalRefiner.RefineSingle(baseline,null,SharedRefinementWeighting.H1OutputNoise,true));
        var result=SharedModalRefiner.RefineSingle(baseline,null,SharedRefinementWeighting.EqualChannel);
        Assert.All(result.Refinement!.Review.Poles,p=>{Assert.NotEqual(RefinementReviewStatus.ConditionalFit,p.Status);Assert.Null(p.Channels[0].AfterResidualToNoise);});
    }
    [Fact]
    public void SourceAssumptionsCancellationAndCorruptSavedDataAreGuarded()
    {
        var (baseline,m)=Prepare();
        Assert.Throws<ArgumentException>(()=>SharedModalRefiner.RefineSingle(baseline,m.Data.SignalTransfer,SharedRefinementWeighting.H1OutputNoise));
        Assert.Throws<ArgumentException>(()=>SharedModalRefiner.RefineSingle(baseline,NoisySharedFixture.Create(.001,51)[1].Data.SignalTransfer,SharedRefinementWeighting.H1OutputNoise,true));
        Assert.ThrowsAny<OperationCanceledException>(()=>SharedModalRefiner.RefineSingle(baseline,m.Data.SignalTransfer,SharedRefinementWeighting.EqualChannel,token:new(true)));
        var result=SharedModalRefiner.RefineSingle(baseline,m.Data.SignalTransfer,SharedRefinementWeighting.H1OutputNoise,true);
        var data=result.Refinement!.Data;
        foreach(var corrupted in new[]{data with {Algorithm=SharedModalRefinement.Algorithm}, data with {NoiseSourceFingerprint=null},data with {Poles=data.Poles.Select((p,i)=>i==0?p with {FrequencyHz=p.FrequencyHz*1.1}:p).ToArray()}})
            Assert.Throws<ArgumentException>(()=>new AdvancedModalResult(baseline.Input,baseline.Options,baseline.Orders,baseline.Selected,baseline.UpperResidual,baseline.LowerResidual,corrupted,m.Data.SignalTransfer));
        Assert.Throws<ArgumentException>(()=>new MeasurementData(m.Data.Frf,view:m.Data.View,advancedModal:result));
    }
    [Fact]
    public void IncompleteModelKeepsQualityWarningAfterOptimization()
    {
        var (baseline,m)=Prepare();var partial=AdvancedModalIdentifier.Reconstruct(baseline,[baseline.Selected[0].PoleKey]);
        var refined=SharedModalRefiner.RefineSingle(partial,m.Data.SignalTransfer,SharedRefinementWeighting.H1OutputNoise,true);
        Assert.Equal(RefinementReviewStatus.NeedsReview,Assert.Single(refined.Refinement!.Review.Poles).Status);
    }
    [Fact]
    public void CancelDuringIterationAndUnconfirmedNoisePreserveTheOriginalModel()
    {
        var (baseline,m)=Prepare(51);using var cancellation=new CancellationTokenSource();
        Assert.ThrowsAny<OperationCanceledException>(()=>SharedModalRefiner.RefineSingle(baseline,m.Data.SignalTransfer,SharedRefinementWeighting.EqualChannel,token:cancellation.Token,progress:new CancelOnProgress(cancellation)));
        Assert.Null(baseline.Refinement);
        var unconfirmed=SharedModalRefiner.RefineSingle(baseline,m.Data.SignalTransfer,SharedRefinementWeighting.EqualChannel);
        Assert.All(unconfirmed.Refinement!.Review.Poles,p=>{Assert.NotEqual(RefinementReviewStatus.ConditionalFit,p.Status);Assert.Contains("未确认",p.Reason);});
    }
    private sealed class CancelOnProgress(CancellationTokenSource cancellation) : IProgress<int>
    { public void Report(int value)=>cancellation.Cancel(); }
}
