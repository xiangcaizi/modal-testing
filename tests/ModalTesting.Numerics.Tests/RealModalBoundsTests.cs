using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;
public sealed class RealModalBoundsTests
{
    private static AdvancedModalResult BroadMode()
    {
        const double mass=2,frequency=40,damping=.28;
        var wn=2*Math.PI*frequency;
        var input=new FrequencyResponse(Enumerable.Range(0,601).Select(i=>
        {
            var f=10+i*.15;var s=new Complex(0,2*Math.PI*f);
            return new FrfSample(f,1/(mass*s*s+2*mass*damping*wn*s+mass*wn*wn)+new Complex(1e-8,0)+2e-5/(s*s));
        }),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"independent broad damped oscillator");
        var pole=new ModalPole(4,0,40,.07,PoleStability.New,0,null,null,null);
        return new(input,new(10,100,4,8),[new(4,4,0,null,[pole]),new(6,6,0,null,[]),new(8,8,0,null,[])],[new(pole.Key,0,-1/(4*pole.Pole.Imaginary))],1e-8,2e-5);
    }
    private static RealModalSearchSettings Settings(AdvancedModalResult b,double max=.199)=>new(RealModalSeedSource.Original,20,.0001,max,
        b.SelectedPoles.Select(p=>new RealModalBounds(p.Key,p.FrequencyHz*.8,p.FrequencyHz*1.2,.0001,max)).ToArray());
    private static AdvancedModalResult Attach(AdvancedModalResult b,RealModalFit fit)=>new(b.Input,b.Options,b.Orders,b.Selected,b.UpperResidual,b.LowerResidual,realModal:fit.Data);
    [Fact]
    public void WidenAndContinueRecoversHighDampingWithoutReinterpretingTheOriginalBoundary()
    {
        var b=BroadMode();var narrow=Settings(b);var first=RealModalFitter.Fit(b,RealModalBasis.TransferUnitMass,searchSettings:narrow);
        Assert.Equal(ModalBoundState.Upper,first.Boundaries[0].DampingState);Assert.Equal(.199,first.Data.Modes[0].DampingRatio,9);
        Assert.NotEqual(SharedRefinementStop.Boundary,first.Data.Stop);Assert.Contains(first.ReviewReasons,r=>r.Contains("第 1 阶")&&r.Contains("阻尼达到上限"));
        var widened=narrow with {SeedSource=RealModalSeedSource.PreviousRealModal,MaximumDampingRatio=.5,Bounds=[narrow.Bounds[0] with {MaximumDampingRatio=.5}]};
        var next=RealModalFitter.Fit(Attach(b,first),RealModalBasis.TransferUnitMass,searchSettings:widened);
        Assert.Equal("real-modal",next.Data.SeedSource);Assert.Equal(first.Data.Modes[0].DampingRatio,next.Data.Seeds[0].DampingRatio);
        Assert.InRange(next.RelativeError,0,1e-7);Assert.Equal(.28,next.Data.Modes[0].DampingRatio,6);Assert.Equal(40,next.Data.Modes[0].FrequencyHz,5);
        Assert.True(next.RelativeError<first.RelativeError);Assert.Equal(first.RelativeError,next.Data.InitialRelativeError!.Value,10);
        Assert.Equal(.199,first.Bounds[0].MaximumDampingRatio);Assert.False(next.Boundaries[0].TouchesBoundary);
        var result=Attach(b,next).WithCurrentResult(SingleModalResultKind.RealModal,null);
        var export=ModalTesting.Storage.Exports.ResultExport.Prepare(RealModalFixture.Project(result),new(ModalTesting.Storage.Exports.ExportSource.AdvancedModes,ModalTesting.Storage.Exports.ExportContent.DynamicsParameters,ModalTesting.Storage.Exports.ExportFormat.Csv,ResultSelection:ModalTesting.Storage.Exports.DynamicsResultSelection.RealModal));
        Assert.Equal(.28,export.Dynamics!.EquivalentParameters[0].DampingRatio,6);Assert.Equal(2,export.Dynamics.EquivalentParameters[0].MassKg!.Value,5);
    }
    [Fact]
    public void AllFixedPolesOnlySolveLinearCoefficientsAndAreNotReportedAsBoundaryFailures()
    {
        var b=RealModalFixture.Create(true);var settings=Settings(b) with {Bounds=b.SelectedPoles.Select((p,i)=>new RealModalBounds(p.Key,RealModalFixture.Frequencies[i],RealModalFixture.Frequencies[i],RealModalFixture.Damping[i],RealModalFixture.Damping[i])).ToArray()};
        var fit=RealModalFitter.Fit(b,RealModalBasis.TransferUnitMass,searchSettings:settings);
        Assert.Equal(0,fit.Data.Iterations);Assert.Equal(SharedRefinementStop.Converged,fit.Data.Stop);Assert.InRange(fit.RelativeError,0,1e-12);
        Assert.All(fit.Boundaries,r=>{Assert.Equal(ModalBoundState.Fixed,r.FrequencyState);Assert.Equal(ModalBoundState.Fixed,r.DampingState);Assert.False(r.TouchesBoundary);});
        Assert.Equal(4,fit.InitializationNotes.Count);Assert.DoesNotContain(fit.ReviewReasons,r=>r.Contains("上限")||r.Contains("下限"));
    }
    [Fact]
    public void ExplicitOverlappingRangesAreNotSilentlyClippedAtNeighbourMidpoints()
    {
        var b=RealModalFixture.Create(true);var settings=Settings(b);var fit=RealModalFitter.Fit(b,RealModalBasis.TransferUnitMass,searchSettings:settings);
        Assert.True(settings.Bounds[0].MaximumFrequencyHz>settings.Bounds[1].MinimumFrequencyHz);
        Assert.Equal(settings.Bounds,fit.Bounds);Assert.InRange(fit.RelativeError,0,1e-7);
        Assert.Equal(RealModalFit.BoundedAlgorithm,fit.Data.Algorithm);
    }
    [Theory][InlineData(0,1)][InlineData(.01,1)][InlineData(.1,.05)][InlineData(double.NaN,.2)]
    public void InvalidDampingBoundsCannotStart(double low,double high)
    {
        var b=BroadMode();var settings=Settings(b);settings=settings with {Bounds=[settings.Bounds[0] with {MinimumDampingRatio=low,MaximumDampingRatio=high}]};
        Assert.Throws<ArgumentException>(()=>RealModalFitter.Fit(b,RealModalBasis.TransferUnitMass,searchSettings:settings));Assert.Null(b.RealModal);
    }
    [Fact]
    public void OneFixedParameterLeavesOtherSearchDirectionsAvailable()
    {
        var b=BroadMode();var settings=Settings(b,.5);settings=settings with {Bounds=[settings.Bounds[0] with {MinimumFrequencyHz=40,MaximumFrequencyHz=40}]};
        var fit=RealModalFitter.Fit(b,RealModalBasis.DrivingPoint,searchSettings:settings);
        Assert.Equal(40,fit.Data.Modes[0].FrequencyHz);Assert.Equal(.28,fit.Data.Modes[0].DampingRatio,6);Assert.InRange(fit.RelativeError,0,1e-7);
    }
    [Fact]
    public void LegacyFitsRetainTheirEffectiveBoundsAndNewResultsRejectMissingSettings()
    {
        var b=RealModalFixture.Create();var old=RealModalFitter.Fit(b,RealModalBasis.DrivingPoint);
        Assert.Equal(RealModalFit.Algorithm,old.Data.Algorithm);Assert.Null(old.Data.SearchSettings);
        var (low,high)=RealModalFit.FrequencyBounds(old.Data.Seeds,0,b.Options.MinimumHz,b.Options.MaximumHz);
        Assert.Equal(low,old.Bounds[0].MinimumFrequencyHz);Assert.Equal(high,old.Bounds[0].MaximumFrequencyHz);
        Assert.Throws<ArgumentException>(()=>new RealModalFit(b,old.Data with {Algorithm=RealModalFit.BoundedAlgorithm}));
    }
}
