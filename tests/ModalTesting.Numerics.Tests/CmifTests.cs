using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;
public sealed class CmifTests
{
    [Theory]
    [InlineData(100)] [InlineData(102)]
    public void ComplexSvdResolvesIndependentRepeatedAndNearModeComponents(double second)
    {
        var result = CmifAnalyzer.Calculate(CmifFixture.Input(CmifFixture.Create(secondHz:second)));
        for (var k=0;k<result.Input.Frequencies.Count;k++)
        {
            var f=result.Input.Frequencies[k];var expected=new[]{new FittedMode(100,.01,1e-7).ResponseAt(f).Magnitude,new FittedMode(second,.01,.6e-7).ResponseAt(f).Magnitude}.OrderDescending().ToArray();
            for(var j=0;j<2;j++) Assert.InRange(Math.Abs(result.SingularValues[k][j]/expected[j]-1),0,1e-12);
        }
    }
    [Fact]
    public void RankDeficiencyAndSingleReferenceDoNotInventIndependentComponents()
    {
        var result=CmifAnalyzer.Calculate(CmifFixture.Input(CmifFixture.Create(rankOne:true)));
        Assert.All(result.SingularValues,v=>Assert.InRange(v[1]/v[0],0,1e-14));
        var single=CmifAnalyzer.Calculate(CmifFixture.Input(CmifFixture.Create().Where(m=>m.Definition.Excitation.Code=="F1").ToArray()));
        Assert.All(single.SingularValues,v=>Assert.Single(v));
    }
    [Fact]
    public void PermutationSignsAndCommonGainHaveExpectedMeaning()
    {
        var items=CmifFixture.Create();var first=CmifAnalyzer.Calculate(CmifFixture.Input(items));
        var reverse=CmifAnalyzer.Calculate(CmifFixture.Input(items.Reverse().ToArray())); Assert.Equal(first.Input.Fingerprint,reverse.Input.Fingerprint);
        var changed=items.Select(m=>new Measurement(new(m.Definition.Id,m.Definition.Name,m.Definition.Response with{Direction=MeasurementDirection.NegativeZ},m.Definition.Excitation),
            new(new FrequencyResponse(m.Data.Frf!.Samples.Select(s=>new FrfSample(s.FrequencyHz,-s.Value)),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"Reversed axis"),view:m.Data.View))).ToArray();
        var signs=CmifAnalyzer.Calculate(CmifFixture.Input(changed));var gain=CmifAnalyzer.Calculate(CmifFixture.Input(CmifFixture.Create(gain:1e80)));
        for(var k=0;k<first.SingularValues.Count;k++) for(var j=0;j<2;j++)
        { Assert.Equal(first.SingularValues[k][j],reverse.SingularValues[k][j]); Assert.Equal(first.SingularValues[k][j],signs.SingularValues[k][j]); Assert.InRange(Math.Abs(gain.SingularValues[k][j]/first.SingularValues[k][j]/1e80-1),0,1e-12); }
    }
    [Theory]
    [InlineData("missing")] [InlineData("duplicate")] [InlineData("grid")] [InlineData("coordinate")] [InlineData("direction")] [InlineData("range")]
    public void InvalidMatrixCannotBeCalculated(string kind)
    {
        var items=CmifFixture.Create();
        if(kind=="missing")items=items.Take(3).ToArray();
        if(kind=="duplicate")items=[..items,new(new(Guid.NewGuid(),"Duplicate",items[0].Definition.Response,items[0].Definition.Excitation),items[0].Data)];
        if(kind is "coordinate" or "direction") { var d=items[0].Definition;items[0]=new(new(d.Id,d.Name,kind=="coordinate" ? d.Response with{XMetres=0,YMetres=0,ZMetres=1} : d.Response with{Direction=MeasurementDirection.Unknown},d.Excitation),items[0].Data); }
        if(kind=="grid")items[0]=new(items[0].Definition,new(new FrequencyResponse(items[0].Data.Frf!.Samples.Skip(1),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"Missing row"),view:new(80.1,120,CurveKind.Magnitude)));
        Assert.Throws<ArgumentException>(()=>new FrfMatrixInput(items,kind=="range" ? 79 : 80,120,true));
    }
    [Fact]
    public void ZeroAndCancellationAreExplicit()
    {
        var zero=CmifAnalyzer.Calculate(CmifFixture.Input(CmifFixture.Create(gain:0)));Assert.All(zero.SingularValues,v=>Assert.All(v,s=>Assert.Equal(0,s)));
        using var cancel=new CancellationTokenSource();Assert.Throws<OperationCanceledException>(()=>CmifAnalyzer.Calculate(CmifFixture.Input(),cancel.Token,new Cancel(cancel)));
        Assert.Throws<ArgumentException>(()=>new FrfMatrixInput(CmifFixture.Create(),80,120,false));
        Assert.Throws<ArgumentException>(()=>new CmifResult(CmifFixture.Input(),Enumerable.Repeat(new[]{1d,2d},401)));
    }
    private sealed class Cancel(CancellationTokenSource source):IProgress<int>{public void Report(int value)=>source.Cancel();}
}
