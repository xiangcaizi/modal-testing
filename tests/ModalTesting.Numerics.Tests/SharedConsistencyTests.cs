using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public class SharedConsistencyTests
{
    internal static AdvancedSharedModalInput NearInput(bool collinear=false,double spacing=.25,double second=102,double noise=.001)
    {
        double[][] shapes=collinear ? [[1,.8,.04],[.5,.4,-.02],[.8,.64,.01]] : [[1,.8,.04],[1,-.8,-.02],[.4,1,.01]];
        var items=Enumerable.Range(0,3).Select(c=>
        {
            var random=new Random(30+c);var response=new FrequencyResponse(Enumerable.Range(0,(int)(400/spacing)+1).Select(k=>
            {
                var f=10+k*spacing;var h=new FittedMode(100,.02,shapes[c][0]*1e-7).ResponseAt(f)+new FittedMode(second,.03,shapes[c][1]*1e-7).ResponseAt(f)+new FittedMode(270,.008,shapes[c][2]*1e-7).ResponseAt(f);
                h+=noise*1e-7*new Complex(random.NextDouble()-.5,random.NextDouble()-.5);return new FrfSample(f,h);
            }),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"near-modes-"+c);
            return new Measurement(new(Guid.Parse($"20000000-0000-0000-0000-{c+1:D12}"),$"Near {c}",new($"P{c}",MeasurementDirection.PositiveZ),new("F1",MeasurementDirection.PositiveZ)),new(response,view:new(10,410,CurveKind.Magnitude)));
        }).ToArray();return new(items,new(10,410,4,24),true);
    }
    private static AdvancedSharedModalResult ReconstructTruth(AdvancedSharedModalResult scan,double second)
    {
        var keys=AdvancedModalIdentifier.SuggestShared(scan);var poles=scan.Scan.Poles.Where(p=>keys.Contains(p.Key)).ToArray();
        foreach(var f in new[]{100d,second,270})Assert.Contains(poles,p=>Math.Abs(p.FrequencyHz-f)<.2);
        return AdvancedModalIdentifier.ReconstructShared(scan,new[]{100d,second,270}.Select(f=>poles.MinBy(p=>Math.Abs(p.FrequencyHz-f))!.Key));
    }
    [Fact]
    public void SeparatesOverlappingModesWithDistinctResponseDistributions()
    {
        var scan=AdvancedModalIdentifier.ScanShared(NearInput());var result=ReconstructTruth(scan,102);
        Assert.All(result.Channels,c=>Assert.InRange(c.RelativeError!.Value,0,.02));
        var pair=SharedModalConsistency.CompareSelected(result).First();Assert.True(pair.WidthRatio<1);Assert.True(pair.Mac<.95);Assert.Contains("重叠",pair.Reason);
        var evidence=scan.Consistency!.Evidence.ToDictionary(e=>e.PoleKey);
        Assert.All(result.Scan.SelectedPoles,p=>{Assert.True(evidence[p.Key].Mac>=.95);Assert.True(evidence[p.Key].Consecutive>=2);});
        Assert.InRange(result.Scan.SelectedPoles[0].DampingRatio,.017,.023);Assert.InRange(result.Scan.SelectedPoles[1].DampingRatio,.0255,.0345);
    }
    [Fact]
    public void SimilarDistributionsAndCoarseFrequencyRowsAreExplicitlyFlagged()
    {
        var result=ReconstructTruth(AdvancedModalIdentifier.ScanShared(NearInput(true,1,100.5,0)),100.5);
        var pair=SharedModalConsistency.CompareSelected(result).First();Assert.True(pair.Mac>.95);Assert.Contains("高度相关",pair.Reason);Assert.Contains("两条频率行",pair.Reason);
    }
    [Fact]
    public void ChannelGainsPermutationAndAssessmentCancellationKeepEvidenceMeaning()
    {
        var input=AdvancedSharedFixture.Create();var a=AdvancedModalIdentifier.ScanShared(AdvancedSharedFixture.Input(input));
        var b=AdvancedModalIdentifier.ScanShared(AdvancedSharedFixture.Input(AdvancedSharedFixture.Create([1e6,-1e-4,1e2])));
        var c=AdvancedModalIdentifier.ScanShared(AdvancedSharedFixture.Input(input.Reverse().ToArray()));
        foreach(var f in AdvancedSharedFixture.Frequencies)
        {
            SharedPoleEvidence Closest(AdvancedSharedModalResult r)=>r.Consistency!.Evidence.Single(e=>e.PoleKey==r.Scan.Poles.Where(p=>p.Order==24).MinBy(p=>Math.Abs(p.FrequencyHz-f))!.Key);
            Assert.InRange(Math.Abs(Closest(a).Mac!.Value-Closest(b).Mac!.Value),0,1e-5);Assert.Equal(Closest(a).Passed,Closest(b).Passed);
            Assert.InRange(Math.Abs(Closest(a).Mac!.Value-Closest(c).Mac!.Value),0,1e-12);
        }
        using var cancel=new CancellationTokenSource();Assert.Throws<OperationCanceledException>(()=>AdvancedModalIdentifier.AssessSharedConsistency(a,new(),cancel.Token,new CancelProgress(cancel)));
        Assert.NotNull(a.Consistency);Assert.Empty(a.Scan.Selected);
    }
    private sealed class CancelProgress(CancellationTokenSource cancel):IProgress<int>{public void Report(int order){if(order>=8)cancel.Cancel();}}
    [Fact]
    public void OneObservableResponseDoesNotBecomeJointEvidenceDespiteHighMac()
    {
        var items=AdvancedSharedFixture.Create().Take(2).Select((m,c)=>
        {
            var response=new FrequencyResponse(m.Data.Frf!.Samples.Select(p=>new FrfSample(p.FrequencyHz,
                new FittedMode(c==0 ? 100 : 200,.02,1e-7).ResponseAt(p.FrequencyHz)+new FittedMode(310,.015,(c+1)*1e-7).ResponseAt(p.FrequencyHz))),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"single-observer");
            return new Measurement(m.Definition,new(response,view:m.Data.View));
        }).ToArray();
        var scan=AdvancedModalIdentifier.ScanShared(AdvancedSharedFixture.Input(items));
        var keys=AdvancedModalIdentifier.SuggestShared(scan);
        Assert.DoesNotContain(scan.Scan.Poles.Where(p=>keys.Contains(p.Key)),p=>Math.Abs(p.FrequencyHz-100)<.1 || Math.Abs(p.FrequencyHz-200)<.1);
        Assert.Contains(scan.Scan.Poles.Where(p=>keys.Contains(p.Key)),p=>Math.Abs(p.FrequencyHz-310)<.1);
        var pole=scan.Scan.Poles.Where(p=>p.Order==24).MinBy(p=>Math.Abs(p.FrequencyHz-100))!;var evidence=scan.Consistency!.Evidence.Single(e=>e.PoleKey==pole.Key);
        Assert.Equal(1,evidence.SupportedResponses);Assert.False(evidence.Passed);Assert.Contains("少于 2",evidence.Reason);
    }
    [Fact]
    public void BrokenOrderEvidenceBreaksTheJointStableChain()
    {
        var result=AdvancedModalIdentifier.ScanShared(AdvancedSharedFixture.Input());var s=result.Consistency!;
        var estimates=s.Estimates.Select(e=>e.Order==22 ? new SharedOrderEstimate(e.Order,"受控退化",[]) : e).ToArray();
        var checkedResult=new SharedModalConsistency(result.Input,result.Scan,s.Options,estimates);
        Assert.All(checkedResult.Evidence.Where(e=>e.PoleKey.StartsWith("24:")),e=>{Assert.False(e.Passed);Assert.Equal(0,e.Consecutive);Assert.Null(e.Mac);});
    }
}
