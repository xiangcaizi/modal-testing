using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;
public sealed class MatrixRealModalFitterTests
{
    [Theory][InlineData(2,false,2)][InlineData(2,true,2)][InlineData(8,false,2)][InlineData(8,true,3)][InlineData(2,false,1)]
    public void RecoversIndependentPhysicalParametersAndSignedParticipation(int modes,bool signed,int dofs)
    {
        var source=MatrixDynamicsFixture.Create(modes,signed:signed,dofs:dofs);
        var result=MatrixRealModalFitter.Fit(source.Reconstruction!);
        Assert.InRange(result.RelativeError,0,1e-6);
        Assert.Equal(modes,result.Parameters.Count);
        for(var r=0;r<modes;r++)
        {
            var p=result.Parameters[r];Assert.InRange(Math.Abs(p.FrequencyHz/MatrixDynamicsFixture.Frequencies[r]-1),0,1e-5);
            Assert.InRange(Math.Abs(p.DampingRatio/MatrixDynamicsFixture.Damping(r)-1),0,1e-4);
            var reference=Enumerable.Range(0,dofs).MaxBy(j=>Math.Abs(MatrixDynamicsFixture.Shape(r,j)));
            var factor=MatrixDynamicsFixture.Shape(r,reference);
            Assert.InRange(Math.Abs(p.MassKg!.Value/(MatrixDynamicsFixture.Masses[r]/(factor*factor))-1),0,1e-4);
            for(var j=0;j<dofs;j++) Assert.InRange(Math.Abs(p.Shape[j]-MatrixDynamicsFixture.Shape(r,j)/factor),0,1e-4);
        }
        if(dofs>1) Assert.All(result.Samples[1].Zip(result.Samples[dofs]),v=>Assert.Equal(v.First,v.Second));
    }
    [Fact]
    public void IdentifiesCommonPolesFromFourRawFrfsBeforeRealMatrixRefit()
    {
        var input=MatrixDynamicsFixture.Create().Scan.Input;
        var scan=PolyreferenceModalIdentifier.Scan(input,new(2,12));
        var order=scan.Orders.Last(o=>MatrixDynamicsFixture.Frequencies.Take(2).All(f=>o.Poles.Any(p=>Math.Abs(p.FrequencyHz-f)<.5)));
        var selected=MatrixDynamicsFixture.Frequencies.Take(2).Select(f=>order.Poles.MinBy(p=>Math.Abs(p.FrequencyHz-f))!.Key);
        var reconstruction=PolyreferenceReconstructor.Reconstruct(scan,selected);
        var fit=MatrixRealModalFitter.Fit(reconstruction);
        Assert.InRange(fit.RelativeError,0,1e-6);
        Assert.InRange(fit.Parameters[0].MassKg!.Value,1.9999,2.0001);
        Assert.InRange(fit.Parameters[1].MassKg!.Value,3.4999,3.5001);
    }
    [Fact]
    public void NoiseAndNonreciprocityAreNotConcealedBySymmetricFit()
    {
        var result=MatrixRealModalFitter.Fit(MatrixDynamicsFixture.Create(noise:.01,nonreciprocal:true).Reconstruction!);
        Assert.True(result.NeedsReview);Assert.True(result.ReciprocityError>.1);
        Assert.Contains(result.ReviewReasons,r=>r.Contains("互易"));
        Assert.True(result.RelativeError>.05);
    }
    [Fact]
    public void CancellationAndMismatchedCoordinateSetsAreRejected()
    {
        Assert.Throws<OperationCanceledException>(()=>MatrixRealModalFitter.Fit(MatrixDynamicsFixture.Create().Reconstruction!,new(true)));
        var scan=PolyreferenceModalIdentifier.Scan(PolyreferenceFixture.Create(),new(2,8));
        var poles=scan.Orders.Last().Poles.Take(2).Select(p=>p.Key);
        var fit=PolyreferenceReconstructor.Reconstruct(scan,poles);
        Assert.Throws<ArgumentException>(()=>MatrixRealModalFitter.Fit(fit));
    }
}
