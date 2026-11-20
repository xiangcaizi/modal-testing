using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;
public sealed class SingleCandidateReviewTests
{
    [Theory]
    [InlineData(7)] [InlineData(51)] [InlineData(913)]
    public void StrictReviewPreservesFourLowNoiseModesAndExposesAllCriteria(int seed)
    {
        var m=NoisySharedFixture.Create(.001,seed)[1]; var legacy=AdvancedModalIdentifier.Scan(m.Data.Frf!,new(20,400,4,20));
        var result=AdvancedModalIdentifier.AssessSingleCandidates(legacy,m.Data.SignalTransfer,new());
        var keys=AdvancedModalIdentifier.Suggest(result); Assert.Equal(4,keys.Count);
        var selected=result.Poles.Where(p=>keys.Contains(p.Key)).ToArray();
        Assert.All(NoisySharedFixture.Frequencies,f=>Assert.Contains(selected,p=>Math.Abs(p.FrequencyHz/f-1)<.001));
        Assert.Equal(JsonSerializer.Serialize(legacy.Orders),JsonSerializer.Serialize(result.Orders)); Assert.Null(legacy.CandidateReview);
        Assert.All(result.CandidateReview!.Evidence.Where(e=>e.Status==SharedCandidateStatus.Recommended),e=>
        { Assert.True(e.OverallQualityPassed && e.Resolved && e.BandCovered);Assert.True(e.RecommendationConsecutive>=2);Assert.True(e.Response!.AmplitudeSupported);Assert.True(e.Response.OrderRelativeError<=.05); });
        var reconstructed=AdvancedModalIdentifier.Reconstruct(result,keys);
        Assert.Equal(JsonSerializer.Serialize(result.CandidateReview.Data),JsonSerializer.Serialize(reconstructed.CandidateReview!.Data));
        var refined=SharedModalRefiner.RefineSingle(reconstructed,m.Data.SignalTransfer,SharedRefinementWeighting.EqualChannel);
        var reviewed=AdvancedModalIdentifier.AssessSingleCandidates(refined,m.Data.SignalTransfer,new(NoiseAssumptionsConfirmed:true));
        Assert.Equal(refined.Selected,reviewed.Selected);Assert.Equal(JsonSerializer.Serialize(refined.Refinement!.Data),JsonSerializer.Serialize(reviewed.Refinement!.Data));
        Assert.Equal(JsonSerializer.Serialize(result.CandidateReview.Data.Estimates),JsonSerializer.Serialize(reviewed.CandidateReview!.Data.Estimates));
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void PureNoiseAndUnresolvedCoherentLineDoNotBecomeRecommended(bool line)
    {
        var m=NoisySharedFixture.Create(.003,7,onlyNoise:true,narrowInterference:line?1e-8:0)[1];
        var scan=AdvancedModalIdentifier.Scan(m.Data.Frf!,new(20,400,4,20));
        foreach(var confirmed in new[]{false,true})
            Assert.Empty(AdvancedModalIdentifier.Suggest(AdvancedModalIdentifier.AssessSingleCandidates(scan,m.Data.SignalTransfer,new(NoiseAssumptionsConfirmed:confirmed))));
    }
    [Theory]
    [InlineData(0,64,"全零")] [InlineData(.003,2,"少于 4")]
    public void MissingNoiseEvidenceCannotPassNoisePolicy(double noise,int averages,string reason)
    {
        var m=NoisySharedFixture.Create(noise,averages:averages)[1]; var scan=AdvancedModalIdentifier.Scan(m.Data.Frf!,new(20,400,4,20));
        var review=AdvancedModalIdentifier.AssessSingleCandidates(scan,m.Data.SignalTransfer,new(NoiseAssumptionsConfirmed:true));
        Assert.Empty(AdvancedModalIdentifier.Suggest(review));Assert.Contains(reason,review.CandidateReview!.Noise.Reason);
        Assert.All(review.CandidateReview.Evidence.Where(e=>e.Response is not null),e=>{Assert.Null(e.Response!.ResidualToNoiseRatio);Assert.Null(e.Response.ModalToNoiseRatio);});
    }
    [Fact]
    public void ImportedFrfKeepsStrictRuleButCannotInventH1Evidence()
    {
        var m=NoisySharedFixture.Create(.001)[1];var scan=AdvancedModalIdentifier.Scan(m.Data.Frf!,new(20,400,4,20));
        var strict=AdvancedModalIdentifier.AssessSingleCandidates(scan,null,new());Assert.Equal(4,AdvancedModalIdentifier.Suggest(strict).Count);
        var conditional=AdvancedModalIdentifier.AssessSingleCandidates(strict,null,new(NoiseAssumptionsConfirmed:true));
        Assert.Empty(AdvancedModalIdentifier.Suggest(conditional));Assert.Contains("缺少 H1",conditional.CandidateReview!.Noise.Reason);
    }
    [Fact]
    public void FailedEstimationBreaksRecommendationAndStrictUsesFivePercent()
    {
        var m=NoisySharedFixture.Create(.001)[1];var scan=AdvancedModalIdentifier.AssessSingleCandidates(AdvancedModalIdentifier.Scan(m.Data.Frf!,new(20,400,4,20)),m.Data.SignalTransfer,new());
        var data=scan.CandidateReview!.Data;
        var broken=new SingleCandidateReview(scan,m.Data.SignalTransfer,data with {Estimates=data.Estimates.Select(e=>e.Order==18?new SingleOrderEstimate(18,"受控失败",[],0,0):e).ToArray()});
        Assert.All(broken.Evidence.Where(e=>e.PoleKey.StartsWith("20:")),e=>{Assert.Equal(0,e.RecommendationConsecutive);Assert.NotEqual(SharedCandidateStatus.Recommended,e.Status);});
        var poor=new SingleCandidateReview(scan,m.Data.SignalTransfer,data with {Estimates=data.Estimates.Select(e=>e.Failure is not null?e:e with {Residues=e.Residues.Select(r=>r with {Real=r.Real*.9,Imaginary=r.Imaginary*.9}).ToArray(),UpperResidual=e.UpperResidual*.9,LowerResidual=e.LowerResidual*.9}).ToArray()});
        Assert.DoesNotContain(poor.Evidence,e=>e.Status==SharedCandidateStatus.Recommended);
        Assert.Contains(poor.Evidence,e=>e.Response?.OrderRelativeError>.05 && e.Response?.OrderRelativeError<.11);
    }
    [Fact]
    public void SnapshotValidationAndCancellationDoNotMutateScan()
    {
        var m=NoisySharedFixture.Create(.001)[1];var scan=AdvancedModalIdentifier.Scan(m.Data.Frf!,new(20,400,4,20));
        using var cancel=new CancellationTokenSource();
        Assert.ThrowsAny<OperationCanceledException>(()=>AdvancedModalIdentifier.AssessSingleCandidates(scan,m.Data.SignalTransfer,new(),cancel.Token,new CancelAfterOrder(cancel)));
        Assert.Null(scan.CandidateReview);
        var result=AdvancedModalIdentifier.AssessSingleCandidates(scan,m.Data.SignalTransfer,new());var data=result.CandidateReview!.Data;
        foreach(var invalid in new[]{data with {Options=new("unknown")},data with {NoiseSourceFingerprint=null},data with {Estimates=data.Estimates.Skip(1).ToArray()},data with {Estimates=data.Estimates.Select(e=>e with {UpperResidual=double.NaN}).ToArray()}})
            Assert.Throws<ArgumentException>(()=>new SingleCandidateReview(scan,m.Data.SignalTransfer,invalid));
        Assert.Throws<ArgumentException>(()=>new SingleCandidateReview(scan,NoisySharedFixture.Create(.001,51)[1].Data.SignalTransfer,data));
        Assert.Throws<ArgumentException>(()=>new MeasurementData(m.Data.Frf,advancedModal:result));
    }
    private sealed class CancelAfterOrder(CancellationTokenSource source):IProgress<int> { public void Report(int value)=>source.Cancel(); }
}
