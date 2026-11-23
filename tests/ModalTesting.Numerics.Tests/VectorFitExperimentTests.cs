using Complex = System.Numerics.Complex;
using MathNet.Numerics.LinearAlgebra;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;
public sealed class VectorFitExperimentTests
{
    private static FrfSample[] Samples() => Enumerable.Range(0,761).Select(i =>
    {
        var f=20+i*.5; var h=new Complex(1e-9,0);
        foreach(var (hz,z,g) in new[]{(88d,.015,1e-7),(95d,.012,-5e-8),(210d,.02,2e-8)}) h+=new FittedMode(hz,z,g).ResponseAt(f);
        return new FrfSample(f,h);
    }).ToArray();
    [Fact]
    public void RealBlockSigmaZerosAgreeWithIndependentComplexStateSpace()
    {
        Complex[] poles=[new(-.2,0),new(-.05,.4)]; double[] c=[.02,.01,-.015];
        var relocated=VectorFitExperiment.Relocate(poles,c); Assert.Equal(0,relocated.Flipped);
        Complex[] full=[poles[0],poles[1],Complex.Conjugate(poles[1])]; Complex[] residues=[c[0],new(c[1],c[2]),new(c[1],-c[2])];
        var a=Matrix<Complex>.Build.Dense(3,3,(i,j)=>(i==j?full[i]:Complex.Zero)-residues[j]);
        var expected=a.Evd().EigenValues;
        foreach(var p in relocated.Poles)
        {
            Assert.True(expected.Min(e=>Complex.Abs(p-e))<1e-10);
            var sigma=Complex.One+Enumerable.Range(0,3).Aggregate(Complex.Zero,(v,j)=>v+residues[j]/(p-full[j]));
            Assert.True(sigma.Magnitude<1e-9);
        }
        var flipped=VectorFitExperiment.Relocate([new Complex(.2,0)],[0]); Assert.Equal(1,flipped.Flipped); Assert.Equal(-.2,flipped.Poles[0].Real,12);
    }
    [Fact]
    public void WeightedResidualAndRelocationAgreeWithFullIndependentSvd()
    {
        var band=Samples(); Complex[] poles=[new(-.02,.2),new(-.03,.5)]; var n=band.Length; var scale=band.Max(s=>s.Magnitude);
        var weights=Enumerable.Range(0,n).Select(k=>.2+.8*k/(n-1d)).ToArray();
        var a=Matrix<double>.Build.Dense(2*n,9);var y=Vector<double>.Build.Dense(2*n);
        for(var k=0;k<n;k++)
        {
            var s=new Complex(0,band[k].FrequencyHz/400);var h=band[k].Value/scale; a[k,4]=weights[k];y[k]=h.Real*weights[k];y[k+n]=h.Imaginary*weights[k];
            for(var j=0;j<4;j++)
            {
                var p=poles[j/2];var b=j%2==0 ? 1/(s-p)+1/(s-Complex.Conjugate(p)) : Complex.ImaginaryOne*(1/(s-p)-1/(s-Complex.Conjugate(p)));
                a[k,j]=b.Real*weights[k];a[k+n,j]=b.Imaginary*weights[k];var z=-h*b;a[k,j+5]=z.Real*weights[k];a[k+n,j+5]=z.Imaginary*weights[k];
            }
        }
        var direct=a.Svd(true).Solve(y);var fit=VectorFitExperiment.FitRelocation(band,poles,400,weights);
        Assert.All(Enumerable.Range(0,4),j=>Assert.InRange(Math.Abs(fit.Denominator[j]-direct[j+5]),0,1e-8));
        var ar=a.SubMatrix(0,2*n,0,5);var dr=ar.Svd(true).Solve(y);var residues=VectorFitExperiment.FitResidues(band,poles,400,weights);
        Assert.Equal((ar*dr-y).L2Norm()/y.L2Norm(),residues.Error,10);
        Assert.All(Enumerable.Range(0,5),j=>Assert.Equal(dr[j],residues.Coefficients[j],9));
    }
    [Fact]
    public void ExactPolesFitAnalyticResponseAndWeightsAreScaleInvariant()
    {
        var band=Samples();var poles=new[]{(88d,.015),(95d,.012),(210d,.02)}.Select(v=>new Complex(-v.Item2*v.Item1/400,v.Item1*Math.Sqrt(1-v.Item2*v.Item2)/400)).ToArray();
        var weights=Enumerable.Range(0,band.Length).Select(k=>.1+.9*k/(band.Length-1d)).ToArray();
        var a=VectorFitExperiment.FitResidues(band,poles,400,weights); Assert.True(a.Error<1e-12);
        var b=VectorFitExperiment.FitResidues(band.Select(s=>new FrfSample(s.FrequencyHz,s.Value*17)).ToArray(),poles,400,weights.Select(w=>w*13).ToArray());
        Assert.Equal(a.Error,b.Error,12); Assert.All(Enumerable.Range(0,a.Coefficients.Length),j=>Assert.Equal(a.Coefficients[j],b.Coefficients[j],10));
    }
    [Fact]
    public void CleanScanRecoversCloseModesAndKeepsMinimumTrainingScoreWithoutChangingMatching()
    {
        var band=Samples();var input=new FrequencyResponse(band,FrfUnit.MetresPerNewton,UnitOrigin.Derived,"VF unit identity");
        var result=VectorFitExperiment.Scan(input,new(20,400,4,12),Enumerable.Repeat(1d,band.Length).ToArray());
        Assert.All(result.Trace,t=>{Assert.Null(t.Failure);Assert.Equal(9,t.Steps.Length);Assert.Equal(t.Steps.MinBy(s=>s.Error)!.Iteration,t.BestIteration);});
        foreach(var f in new[]{88,95,210}) Assert.Contains(result.Result.Poles,p=>Math.Abs(p.FrequencyHz/f-1)<.001 && p.Consecutive>=2);
        var match=typeof(VectorFitExperiment).GetMethod("Match",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!;
        var original=typeof(ModalTesting.Numerics.ModalFitting.AdvancedModalIdentifier).GetMethod("Match",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!;
        ModalPole[] prior=[new(4,0,100,.02,PoleStability.New,0,null,null,null),new(4,1,101,.03,PoleStability.New,0,null,null,null)];
        object[] args=[6,new List<(double,double)>{(100.1,.021),(100.3,.031),(101.2,.03)},prior,new ModalScanOptions(20,400)];
        Assert.Equal((ModalPole[])original.Invoke(null,args)!,(ModalPole[])match.Invoke(null,args)!);
    }
    [Fact]
    public void InvalidWeightsAndCancellationNeverReturnPartialSuccess()
    {
        var band=Samples();var input=new FrequencyResponse(band,FrfUnit.MetresPerNewton,UnitOrigin.Derived,"VF guards");
        Assert.Throws<ArgumentException>(()=>VectorFitExperiment.Scan(input,new(20,400),new double[band.Length]));
        Assert.ThrowsAny<OperationCanceledException>(()=>VectorFitExperiment.Scan(input,new(20,400),Enumerable.Repeat(1d,band.Length).ToArray(),new(true)));
    }
    [Fact]
    public void NewValidationHasPredeclaredControlsAndWeakModeLabels()
    {
        Assert.Equal(8,VectorFitCase.Validation.Count);Assert.Equal(4,VectorFitCase.Seeds.Length);
        Assert.Equal(2,VectorFitCase.Validation.Count(c=>c.Structure.TruthModes.Length==0));
        Assert.Equal(2,VectorFitCase.Validation.Sum(c=>c.WeakIndices.Length));
        Assert.All(VectorFitCase.Validation,c=>Assert.All(Enumerable.Range(20,381),f=>Assert.True(double.IsFinite(c.NoiseMultiplier(f))&&c.NoiseMultiplier(f)>0)));
    }
}
