using System.Numerics;
using System.Reflection;
using ModalTesting.TestSupport;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Numerics.ModalFitting;

namespace ModalTesting.Numerics.Tests;
public class InitialIdentificationRangeTests
{
    private static FrequencyResponse Response(double z = .3, bool two = false, int output = 0, int reference = 0) =>
        new(Enumerable.Range(0, 481).Select(i => {
            double f = 20 + i * .5; var s = new Complex(0, 2 * Math.PI * f);
            var value = Complex.Zero;
            for (int j=0;j<(two?2:1);j++) {
                double w=2*Math.PI*(j==0?100:180), damping=j==0?z:.02;
                double gain=(output==0?1:j==0?.4:1.3)*(reference==0?1:j==0?.3:1.1);
                value += gain/(s*s+2*damping*w*s+w*w);
            }
            return new FrfSample(f,value);
        }), FrfUnit.MetresPerNewton, UnitOrigin.Derived, "Independent second-order oscillators");
    private static Measurement[] Items(double damping = .3) => Enumerable.Range(0,4).Select(c => new Measurement(
        new(Guid.NewGuid(),$"H{c}",new($"R{c/2}",MeasurementDirection.PositiveZ),new($"F{c%2}",MeasurementDirection.PositiveZ)),
        new(Response(damping,two:true,output:c/2,reference:c%2),view:new(20,260,CurveKind.Magnitude)))).ToArray();
    private static LocalModalSearchSettings Bounds(bool two=false) => new(two ?
        [new("1",20,140,.00001,.6),new("2",140,260,.00001,.6)] : [new("1",20,260,.00001,.6)]);

    [Fact]
    public void SingleJointAndCommonCoverageDiagnosticsUseDataRatherThanParameterLimits()
    {
        var singleBounds = new LocalModalSearchSettings([new("1", 99, 101, .001, .1)]);
        var jointBounds = new LocalModalSearchSettings([singleBounds.Bounds[0], new("2", 179, 181, .001, .1)]);
        var single = new IsolatedModeFitter().Fit(Response(.02), 20, 260, searchSettings: singleBounds);
        var joint = new JointModeFitter().Fit(Response(.02, two: true), 20, 260, [100, 180], searchSettings: jointBounds);
        var shared = new SharedModeFitter().Fit(new(Items(.02).Where((_, i) => i % 2 == 0),
            MultiModeSource.ImportedFrf, 20, 260, [100, 180], true, jointBounds));
        foreach (var warnings in new[] { single.Warnings, joint.Warnings, shared.Warnings })
            Assert.DoesNotContain(warnings, w => w.Contains("覆盖共振两侧"));
        Assert.InRange(Math.Abs(single.DampingRatio - .02), 0, 1e-6);
        Assert.All(joint.Modes, m => Assert.InRange(Math.Abs(m.DampingRatio - .02), 0, 1e-6));
        Assert.All(shared.Modes, m => Assert.InRange(Math.Abs(m.DampingRatio - .02), 0, 1e-6));
    }
    [Theory][InlineData(.3)][InlineData(.00005)]
    public void SingleFitRecoversOutsideFormerDampingBounds(double damping)
    {
        var input=Response(damping);var bounds=Bounds();
        var fit=new IsolatedModeFitter().Fit(input,20,260,searchSettings:bounds);
        Assert.InRange(fit.FrequencyHz,99.999,100.001);
        Assert.InRange(Math.Abs(fit.DampingRatio-damping),0,damping*1e-3);
        Assert.Equal(bounds.Bounds,fit.SearchSettings!.Bounds);
        var e=Assert.Throws<ArgumentException>(()=>new IsolatedModeFitter().Fit(input,20,260));
        Assert.Contains("第 1 阶",e.Message);Assert.Contains("阻尼",e.Message);
    }
    [Fact]
    public void JointAndSharedFitUseEachModesOwnBounds()
    {
        var bounds=Bounds(true);
        var joint=new JointModeFitter().Fit(Response(two:true),20,260,[100,180],searchSettings:bounds);
        var shared=new SharedModeFitter().Fit(new(Items().Where((_,i)=>i%2==0),MultiModeSource.ImportedFrf,20,260,[100,180],true,bounds));
        Assert.InRange(joint.Modes[0].DampingRatio,.2999,.3001);
        Assert.InRange(shared.Modes[0].DampingRatio,.2999,.3001);
        Assert.InRange(shared.Modes[1].FrequencyHz,179.99,180.01);
        var overlap = new LocalModalSearchSettings([bounds.Bounds[0] with { MaximumFrequencyHz=160 },bounds.Bounds[1]]);
        Assert.Contains("重叠",Assert.Throws<ArgumentException>(()=>overlap.Validate(20,260,[100,180])).Message);
    }
    [Theory][InlineData(ModalIdentificationMethod.Lscf)][InlineData(ModalIdentificationMethod.VectorFitting)]
    public void SingleScanFilterCanRetainThirtyPercentDamping(ModalIdentificationMethod method)
    {
        var options=new ModalScanOptions(20,260,4,12){Method=method};
        var old=AdvancedModalIdentifier.Scan(Response(two:true),options);
        Assert.DoesNotContain(old.Poles,p=>p.DampingRatio>=.2);
        var scan=AdvancedModalIdentifier.Scan(Response(two:true),options with {DampingRange=new(0,.6)});
        Assert.Contains(scan.Poles,p=>Math.Abs(p.FrequencyHz-100)<1 && Math.Abs(p.DampingRatio-.3)<.01);
    }
    [Fact]
    public void SharedAndMatrixScansRetainConfiguredDampingRange()
    {
        var items=Items();var options=new ModalScanOptions(20,260,4,12){DampingRange=new(0,.6)};
        var shared=AdvancedModalIdentifier.ScanShared(new(items.Where((_,i)=>i%2==0),options,true));
        Assert.Contains(shared.Scan.Poles,p=>Math.Abs(p.FrequencyHz-100)<1 && Math.Abs(p.DampingRatio-.3)<.01);
        var matrix=PolyreferenceModalIdentifier.Scan(new(items,20,260,true),new(2,8){DampingRange=new(0,.6)});
        Assert.Contains(matrix.Poles,p=>Math.Abs(p.FrequencyHz-100)<1 && Math.Abs(p.DampingRatio-.3)<.01);
    }
    [Fact]
    public void GlobalMatchingRetainsTwoEligibleNeighbouringChains()
    {
        var method=typeof(AdvancedModalIdentifier).GetMethod("Match",BindingFlags.Static|BindingFlags.NonPublic)!;
        ModalPole[] previous=[new(4,0,100,.01,PoleStability.New,0,null,null,null),new(4,1,101.2,.01,PoleStability.New,0,null,null,null)];
        var values=new List<(double,double)>{(99.5,.01),(100.3,.01)};
        var matched=(ModalPole[])method.Invoke(null,[6,values,previous,new ModalScanOptions(20,260)])!;
        Assert.All(matched,p=>Assert.NotNull(p.PreviousIndex));Assert.Equal(2,matched.Select(p=>p.PreviousIndex).Distinct().Count());
        var matrixMethod=typeof(PolyreferenceModalIdentifier).GetMethod("Match",BindingFlags.Static|BindingFlags.NonPublic)!;
        PolyreferencePole P(int degree,int index,double hz) => new(degree,index,hz,.01,[Complex.One,Complex.Zero],0,false);
        var matrix=(IReadOnlyList<PolyreferencePole>)matrixMethod.Invoke(null,[new[]{P(4,0,99.5),P(4,1,100.3)},new[]{P(2,0,100),P(2,1,101.2)},new PolyreferenceScanOptions()])!;
        Assert.All(matrix,p=>Assert.Equal(1,p.StableTransitions));
    }
    [Theory]
    [InlineData(0, false)][InlineData(0, true)][InlineData(1, false)][InlineData(1, true)]
    [InlineData(2, false)][InlineData(2, true)][InlineData(3, false)][InlineData(3, true)]
    public void AllScansKeepTheKnownModeInsideBothDampingLimits(int method, bool reversed)
    {
        FrequencyResponse Direction(FrequencyResponse input) => new(input.Samples.Select(s =>
            new FrfSample(s.FrequencyHz, (reversed ? -1 : 1) * s.Value)), input.SourceUnit, input.UnitOrigin, input.Source);
        // Independent dimensional oscillators: 100 Hz / 3% and 180 Hz / 2%.
        // The damping interval must retain the first physical mode and exclude the second,
        // even when the measured FRF has the opposite force/response sign convention.
        var options = new ModalScanOptions(20, 260, 4, 12) { DampingRange = new(.025, .04) };
        var items = Items(.03).Select(m => new Measurement(m.Definition,
            new(Direction(m.Data.Frf!), view: m.Data.View))).ToArray();
        (double F, double Z)[] poles;
        if (method == 3)
            poles = PolyreferenceModalIdentifier.Scan(new(items, 20, 260, true),
                new(2, 8) { DampingRange = options.DampingRange }).Poles.Select(p => (p.FrequencyHz, p.DampingRatio)).ToArray();
        else
        {
            var scan = method == 2 ? AdvancedModalIdentifier.ScanShared(new(items.Where((_, i) => i % 2 == 0), options, true)).Scan
                : AdvancedModalIdentifier.Scan(Direction(Response(.03, two: true)), options with
                    { Method = method == 0 ? ModalIdentificationMethod.Lscf : ModalIdentificationMethod.VectorFitting });
            poles = scan.Poles.Select(p => (p.FrequencyHz, p.DampingRatio)).ToArray();
        }
        Assert.Contains(poles, p => Math.Abs(p.F - 100) < .1 && Math.Abs(p.Z - .03) < .001);
        Assert.DoesNotContain(poles, p => Math.Abs(p.F - 180) < 1);
        Assert.All(poles, p => Assert.True(p.Z > .025 && p.Z < .04));
    }
    [Fact]
    public void MatrixBoundedV2RemainsReadableAndNewSolverUsesV3()
    {
        var baseline=MatrixDynamicsFixture.Create().Reconstruction!;
        var seeds=baseline.Selected.OrderBy(p=>p.FrequencyHz).Select(p=>new RealModalSeed(p.Key,p.FrequencyHz,p.DampingRatio)).ToArray();
        var bounds=seeds.Select(p=>RealModalSearchSettings.DefaultBounds(p,20,.0001,.199,baseline.Scan.Input.MinimumHz,baseline.Scan.Input.MaximumHz)).ToArray();
        var settings=new RealModalSearchSettings(RealModalSeedSource.Original,20,.0001,.199,bounds);
        var fit=MatrixRealModalFitter.Fit(baseline,searchSettings:settings);
        Assert.Equal(MatrixRealModalFit.BoundedAlgorithm,fit.Data.Algorithm);
        var legacy=new MatrixRealModalFit(baseline,fit.Data with {Algorithm=MatrixRealModalFit.LegacyBoundedAlgorithm});
        Assert.Equal(fit.Data.Modes.Select(m=>m.FrequencyHz),legacy.Data.Modes.Select(m=>m.FrequencyHz));
        Assert.Equal(fit.Data.Modes.SelectMany(m=>m.StaticVector),legacy.Data.Modes.SelectMany(m=>m.StaticVector));
    }
    [Fact]
    public void RefinementDefaultsContainSelectedLowAndHighDampingSeeds()
    {
        var range=RealModalSearchSettings.SuggestedDampingRange([new("a",100,.00005),new("b",180,.3)]);
        Assert.True(range.Low<.00005 && range.High>.3);
        var nearCritical=RealModalSearchSettings.SuggestedDampingRange([new("c",200,.9999)]);
        Assert.True(nearCritical.High>=.9999 && nearCritical.High<1);
        Assert.Throws<ArgumentException>(()=>new ModalDampingRange(0,1).Validate());
        Assert.Throws<ArgumentException>(()=>new ModalDampingRange(.5,.2).Validate());
    }
}
