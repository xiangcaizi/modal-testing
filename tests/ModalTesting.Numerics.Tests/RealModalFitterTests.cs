using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;
namespace ModalTesting.Numerics.Tests;
public sealed class RealModalFitterTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public void DrivingPointFitsMassStiffnessAndDampingFromComplexFrf(bool noisy)
    {
        var original=RealModalFixture.Create(noisy:noisy);var fit=RealModalFitter.Fit(original,RealModalBasis.DrivingPoint);
        Assert.InRange(fit.RelativeError,0,noisy?.005:1e-7);
        for(var i=0;i<2;i++)
        {
            var p=fit.Parameters[i];var wn=2*Math.PI*RealModalFixture.Frequencies[i];var tolerance=noisy?.02:1e-5;
            Assert.InRange(Math.Abs(p.FrequencyHz/RealModalFixture.Frequencies[i]-1),0,tolerance);
            Assert.InRange(Math.Abs(p.MassKg!.Value/RealModalFixture.Masses[i]-1),0,tolerance);
            Assert.InRange(Math.Abs(p.StiffnessNPerM!.Value/(RealModalFixture.Masses[i]*wn*wn)-1),0,tolerance);
            Assert.InRange(Math.Abs(p.DampingNsPerM!.Value/(2*RealModalFixture.Damping[i]*RealModalFixture.Masses[i]*wn)-1),0,tolerance);
            Assert.Equal(1,p.InputGain);Assert.Equal(1,p.ResponseGain);
        }
        Assert.Null(original.RealModal);Assert.Null(original.Refinement);
    }
    [Fact]
    public void TransferUsesUnitMassAndSignedParticipationRatherThanClaimingIdentifiedMass()
    {
        var scan=RealModalFixture.Create(transfer:true);var fit=RealModalFitter.Fit(scan,RealModalBasis.TransferUnitMass);
        Assert.InRange(fit.RelativeError,0,1e-7);Assert.Contains("不是测得的真实质量",fit.Interpretation);
        Assert.All(fit.Parameters,p=>Assert.Equal(1,p.MassKg));
        Assert.InRange(Math.Abs(fit.Parameters[0].ResponseGain-.7/2),0,1e-6);
        Assert.InRange(Math.Abs(fit.Parameters[1].ResponseGain+1.2/3.5),0,1e-6);
        foreach(var sample in scan.Band)
        {
            var s=new Complex(0,2*Math.PI*sample.FrequencyHz);var h=new Complex(fit.Data.UpperResidual,0)+fit.Data.LowerResidual/(s*s);
            foreach(var p in fit.Parameters) h+=p.InputGain*p.ResponseGain/(p.MassKg!.Value*s*s+p.DampingNsPerM!.Value*s+p.StiffnessNPerM!.Value);
            Assert.InRange((h-fit.ResponseAt(sample.FrequencyHz)).Magnitude,0,1e-17);
        }
    }
    [Fact]
    public void ExplicitForcePolarityPreservesRawCurveAndPositiveDrivingPointParameters()
    {
        var scan=RealModalFixture.Create(polarity:-1);var fit=RealModalFitter.Fit(scan,RealModalBasis.DrivingPoint,-1);
        Assert.InRange(fit.RelativeError,0,1e-7);Assert.All(fit.Parameters,p=>{Assert.True(p.MassKg>0);Assert.Equal(-1,p.InputGain);});
        Assert.InRange((fit.ResponseAt(27.25)-scan.Band.Single(s=>Math.Abs(s.FrequencyHz-27.25)<1e-9).Value).Magnitude,0,1e-10);
    }
    [Fact]
    public void WrongDirectionCannotTurnNegativeCoefficientsIntoPositiveIdentifiedMassByAbsoluteValue()
    {
        var fit=RealModalFitter.Fit(RealModalFixture.Create(polarity:-1),RealModalBasis.DrivingPoint);
        Assert.True(fit.NeedsReview);Assert.True(fit.RelativeError>.1);Assert.All(fit.Data.Modes,m=>Assert.True(m.StaticCompliance>=0));
    }
    [Fact]
    public void CancellationAndInvalidOptionsLeaveBaselineUntouched()
    {
        var scan=RealModalFixture.Create();
        Assert.Throws<OperationCanceledException>(()=>RealModalFitter.Fit(scan,RealModalBasis.DrivingPoint,token:new(true)));
        Assert.Throws<ArgumentException>(()=>RealModalFitter.Fit(scan,RealModalBasis.DrivingPoint,0));
        Assert.Null(scan.RealModal);
    }
}
