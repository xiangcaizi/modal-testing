using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public class AdvancedSharedIdentifierTests
{
    [Theory]
    [InlineData(0,false)]
    [InlineData(.001,false)]
    [InlineData(.001,true)]
    public void SharedScanFindsSixModesIncludingNodesAndWeakResponses(double noise,bool mixed)
    {
        var scan=AdvancedModalIdentifier.ScanShared(AdvancedSharedFixture.Input(AdvancedSharedFixture.Create(noise:noise,mixedNoise:mixed)));
        var selected=AdvancedModalIdentifier.SuggestShared(scan); var poles=scan.Scan.Poles.Where(p=>selected.Contains(p.Key)).ToArray();
        foreach(var f in AdvancedSharedFixture.Frequencies) Assert.Contains(poles,p=>Math.Abs(p.FrequencyHz-f)<.5);
        var keys=AdvancedSharedFixture.Frequencies.Select(f=>poles.MinBy(p=>Math.Abs(p.FrequencyHz-f))!.Key).ToArray();
        var result=AdvancedModalIdentifier.ReconstructShared(scan,keys);
        Assert.All(result.Channels,c=>Assert.InRange(c.RelativeError!.Value,0,.02));
        for(var j=0;j<6;j++)Assert.InRange(result.Scan.SelectedPoles[j].DampingRatio,(.008+.001*j)*.85,(.008+.001*j)*1.15);
        Assert.Equal(6,result.Shapes.Count);
        foreach(var shape in result.Shapes)
        {
            Assert.InRange(shape.Components.Max(v=>v.Magnitude),1-1e-12,1+1e-12);
            var anchor=result.Input.Channels.ToList().FindIndex(c=>c.Definition.Id==shape.AnchorMeasurementId);
            Assert.InRange(Math.Abs(shape.Components[anchor].Imaginary),0,1e-12);Assert.True(shape.Components[anchor].Real>0);
        }
    }
    [Fact]
    public void ResponseGainsAndPermutationDoNotChangeCommonPoles()
    {
        var original=AdvancedSharedFixture.Create();var baseline=AdvancedModalIdentifier.ScanShared(AdvancedSharedFixture.Input(original));
        var scaled=AdvancedModalIdentifier.ScanShared(AdvancedSharedFixture.Input(AdvancedSharedFixture.Create([1e6,-1e-4,1e2])));
        var permuted=AdvancedModalIdentifier.ScanShared(AdvancedSharedFixture.Input(original.Reverse().ToArray()));
        Assert.Equal(baseline.Scan.Poles,permuted.Scan.Poles);
        foreach(var f in AdvancedSharedFixture.Frequencies)
        {
            var p=baseline.Scan.Poles.Where(p=>p.Consecutive>=2).MinBy(p=>Math.Abs(p.FrequencyHz-f))!;
            var q=scaled.Scan.Poles.Where(p=>p.Consecutive>=2).MinBy(p=>Math.Abs(p.FrequencyHz-f))!;
            Assert.InRange(Math.Abs(p.FrequencyHz-q.FrequencyHz),0,.01);Assert.InRange(Math.Abs(p.DampingRatio-q.DampingRatio),0,1e-4);
        }
    }
    [Fact]
    public void CancellationDuringOrderScanDoesNotReturnPartialResult()
    {
        using var cancel=new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(()=>AdvancedModalIdentifier.ScanShared(AdvancedSharedFixture.Input(),cancel.Token,new CancelProgress(cancel)));
    }
    private sealed class CancelProgress(CancellationTokenSource cancel):IProgress<int>{public void Report(int order){if(order>=8)cancel.Cancel();}}
    [Fact]
    public void RejectsReferenceMismatchGridMismatchAndUnknownDof()
    {
        var items=AdvancedSharedFixture.Create();var options=new ModalScanOptions(10,500);
        Assert.Throws<ArgumentException>(()=>new AdvancedSharedModalInput(items,options,false));
        var d=items[1].Definition;
        var changed=items.ToArray();changed[1]=new(new(d.Id,d.Name,d.Response,new("F2",MeasurementDirection.PositiveZ)),items[1].Data);
        Assert.Throws<ArgumentException>(()=>new AdvancedSharedModalInput(changed,options,true));
        changed[1]=new(new(d.Id,d.Name,new("P1",MeasurementDirection.NegativeZ),d.Excitation),items[1].Data);
        Assert.Throws<ArgumentException>(()=>new AdvancedSharedModalInput(changed,options,true));
        changed[1]=new(new(d.Id,d.Name,new("P2",MeasurementDirection.Unknown),d.Excitation),items[1].Data);
        Assert.Throws<ArgumentException>(()=>new AdvancedSharedModalInput(changed,options,true));
        changed[1]=new(new(d.Id,d.Name,new("P2",MeasurementDirection.PositiveX),d.Excitation),items[1].Data);
        Assert.Equal(3,new AdvancedSharedModalInput(changed,options,true).Channels.Count);
        var frf=items[1].Data.Frf!;changed[1]=new(d,new(new(frf.Samples.Where((_,i)=>i!=200),frf.SourceUnit,frf.UnitOrigin,frf.Source),view:items[1].Data.View));
        Assert.Throws<ArgumentException>(()=>new AdvancedSharedModalInput(changed,options,true));
    }
}
