using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;
namespace ModalTesting.Numerics.Tests;
public sealed class ComplexModalBoundsTests
{
    private static AdvancedModalResult Broad()
    {
        var w=2*Math.PI*40;
        var input=new FrequencyResponse(Enumerable.Range(0,601).Select(i=>{var hz=10+.15*i;var s=new Complex(0,2*Math.PI*hz);return new FrfSample(hz,1/(2*s*s+4*.28*w*s+2*w*w)+new Complex(1e-8,0)+2e-5/(s*s));}),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"independent high-damping mck");
        var pole=new ModalPole(4,0,40,.07,PoleStability.New,0,null,null,null);
        return new(input,new(10,100,4,8),[new(4,4,0,null,[pole]),new(6,6,0,null,[]),new(8,8,0,null,[])],[new(pole.Key,0,-1/(4*pole.Pole.Imaginary))],1e-8,2e-5);
    }
    private static ComplexModalSearchSettings Settings(AdvancedModalResult b,double maximum=.199)=>new(ComplexModalSeedSource.Original,20,.0001,maximum,b.SelectedPoles.Select(p=>new RealModalBounds(p.Key,p.FrequencyHz*.8,p.FrequencyHz*1.2,.0001,maximum)).ToArray());
    [Fact]
    public void WidenedComplexSearchContinuesPreviousPolesAndSeparatesTerminationFromBounds()
    {
        var b=Broad();var settings=Settings(b);var first=SharedModalRefiner.RefineSingle(b,null,SharedRefinementWeighting.EqualChannel,searchSettings:settings);
        Assert.Equal(ModalBoundState.Upper,first.Refinement!.Boundaries[0].DampingState);Assert.NotEqual(SharedRefinementStop.Boundary,first.Refinement.Data.Stop);
        Assert.Contains("上限",first.Refinement.Review.Poles[0].Reason);
        var wide=settings with {SeedSource=ComplexModalSeedSource.PreviousComplex,MaximumDampingRatio=.5,Bounds=[settings.Bounds[0] with {MaximumDampingRatio=.5}]};
        var next=SharedModalRefiner.RefineSingle(first,null,SharedRefinementWeighting.EqualChannel,searchSettings:wide).Refinement!;
        Assert.Equal(first.Refinement.Data.Poles[0].DampingRatio,next.Data.Seeds![0].DampingRatio);
        Assert.Equal(.28,next.Data.Poles[0].DampingRatio,6);Assert.Equal(40,next.Data.Poles[0].FrequencyHz,5);Assert.InRange(next.RelativeErrors[0],0,1e-7);
        Assert.Equal(first.Refinement.AfterWeightedError,next.Data.InitialWeightedError!.Value,9);
    }
    [Fact]
    public void FixedPolesSolveComplexResiduesAndSaveTheProjectionOfInitialValues()
    {
        var b=RealModalFixture.Create(true);var settings=Settings(b) with {Bounds=b.SelectedPoles.Select((p,i)=>new RealModalBounds(p.Key,RealModalFixture.Frequencies[i],RealModalFixture.Frequencies[i],RealModalFixture.Damping[i],RealModalFixture.Damping[i])).ToArray()};
        var fit=SharedModalRefiner.RefineSingle(b,null,SharedRefinementWeighting.EqualChannel,searchSettings:settings).Refinement!;
        Assert.Equal(0,fit.Data.Iterations);Assert.Equal(SharedRefinementStop.Converged,fit.Data.Stop);Assert.InRange(fit.RelativeErrors[0],0,1e-12);
        Assert.All(fit.Boundaries,p=>Assert.False(p.TouchesBoundary));Assert.Equal(4,fit.InitializationNotes.Count);
    }
    [Fact]
    public void OverlappingRangesRemainAuthoritativeAndOneFixedCoordinateDoesNotBlockOthers()
    {
        var b=RealModalFixture.Create(true);var settings=Settings(b);var rows=settings.Bounds.ToArray();rows[0]=rows[0] with {MinimumFrequencyHz=27.25,MaximumFrequencyHz=27.25};settings=settings with {Bounds=rows};
        var fit=SharedModalRefiner.RefineSingle(b,null,SharedRefinementWeighting.EqualChannel,searchSettings:settings).Refinement!;
        Assert.Equal(settings.Bounds,fit.Bounds);Assert.Equal(27.25,fit.Data.Poles[0].FrequencyHz);Assert.InRange(fit.RelativeErrors[0],0,1e-7);
        Assert.Throws<OperationCanceledException>(()=>SharedModalRefiner.RefineSingle(b,null,SharedRefinementWeighting.EqualChannel,token:new(true),searchSettings:settings));
    }
    [Theory][InlineData(0,.3)][InlineData(.01,1)][InlineData(.4,.2)][InlineData(double.NaN,.3)]
    public void InvalidBoundsAreRejected(double low,double high)
    {
        var b=Broad();var settings=Settings(b);settings=settings with {Bounds=[settings.Bounds[0] with {MinimumDampingRatio=low,MaximumDampingRatio=high}]};
        Assert.Throws<ArgumentException>(()=>SharedModalRefiner.RefineSingle(b,null,SharedRefinementWeighting.EqualChannel,searchSettings:settings));Assert.Null(b.Refinement);
    }
}
