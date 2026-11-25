using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class SingleFrfEquivalentTests
{
    [Theory][InlineData(false,1)][InlineData(true,1)][InlineData(true,-1)]
    public void EquivalentOscillatorsReproduceIndependentMeasuredFrfIncludingNegativeContributions(bool transfer,int polarity)
    {
        var baseline=RealModalFixture.Create(transfer,polarity);
        var fit=RealModalFitter.Fit(baseline,RealModalBasis.TransferUnitMass,polarity,useRefinementSeed:false);
        var current=WithFit(baseline,fit.Data);
        var definition=RealModalFixture.Project(baseline,!transfer).SelectedMeasurement.Definition;
        var rows=SingleFrfParameters.Calculate(current,definition);
        var expected=transfer?new[]{2/.7,-3.5/1.2}:RealModalFixture.Masses;
        for(var i=0;i<rows.Count;i++) Assert.Equal(expected[i]*polarity,rows[i].MassKg!.Value,5);
        foreach(var sample in baseline.Band)
        {
            var s=new Complex(0,2*Math.PI*sample.FrequencyHz);
            var h=new Complex(current.CurrentUpperResidual,0)+current.CurrentLowerResidual/(s*s);
            foreach(var row in rows) h+=1/(row.MassKg!.Value*s*s+row.DampingNsPerM!.Value*s+row.StiffnessNPerM!.Value);
            Assert.InRange((h-sample.Value).Magnitude,0,1e-9);
        }
        Assert.Equal(fit.Data.Modes.Select(m=>m.FrequencyHz),rows.Select(m=>m.FrequencyHz));
        Assert.Equal(fit.Data.Modes.Select(m=>m.DampingRatio),rows.Select(m=>m.DampingRatio));
    }
    [Fact]
    public void ZeroContributionHasExplicitReasonAndUnknownRelationshipDoesNotPreventAlgebra()
    {
        var baseline=RealModalFixture.Create(true);var fit=RealModalFitter.Fit(baseline,RealModalBasis.TransferUnitMass);
        var data=fit.Data with {Modes=fit.Data.Modes.Select((m,i)=>i==0?m with {StaticCompliance=0}:m).ToArray()};
        var rows=SingleFrfParameters.Calculate(WithFit(baseline,data),MeasurementDefinition.Unspecified());
        Assert.Null(rows[0].MassKg);Assert.Contains("贡献为零",rows[0].Status);
        Assert.True(rows[1].MassKg<0);Assert.Contains("测量关系未确认",rows[1].Interpretation);
    }
    [Fact]
    public void ComplexResidueIsNeverSilentlyProjectedOrConvertedByTakingAbsoluteValue()
    {
        var baseline=RealModalFixture.Create(true);
        var rows=SingleFrfParameters.Calculate(baseline,RealModalFixture.Project(baseline).SelectedMeasurement.Definition);
        Assert.All(rows,p=>{Assert.Null(p.MassKg);Assert.Null(p.ContributionPerKg);Assert.Contains("复数留数",p.Status);});
        Assert.Equal(baseline.Selected.Select(r=>r.Real),rows.Select(p=>p.ResidueReal));
    }
    [Fact]
    public void SeedChoiceIsExplicitAndMissingRefinementIsRejected()
    {
        var baseline=RealModalFixture.Create(true);
        Assert.Throws<ArgumentException>(()=>RealModalFitter.Fit(baseline,RealModalBasis.TransferUnitMass,useRefinementSeed:true));
        var refined=SharedModalRefiner.RefineSingle(baseline,null,SharedRefinementWeighting.EqualChannel);
        var originalSeed=RealModalFitter.Fit(refined,RealModalBasis.TransferUnitMass,useRefinementSeed:false);
        var refinedSeed=RealModalFitter.Fit(refined,RealModalBasis.TransferUnitMass,useRefinementSeed:true);
        Assert.Equal("original",originalSeed.Data.SeedSource);Assert.Equal("refinement",refinedSeed.Data.SeedSource);
        Assert.Equal(baseline.SelectedPoles.Select(p=>p.FrequencyHz),originalSeed.Data.Seeds.Select(p=>p.FrequencyHz));
        Assert.Equal(refined.Refinement!.Data.Poles.Select(p=>p.FrequencyHz),refinedSeed.Data.Seeds.Select(p=>p.FrequencyHz));
    }
    private static AdvancedModalResult WithFit(AdvancedModalResult b,RealModalFitData data)=>
        new(b.Input,b.Options,b.Orders,b.Selected,b.UpperResidual,b.LowerResidual,realModal:data,currentResult:SingleModalResultKind.RealModal);
}
