using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Numerics.ModalFitting;

namespace ModalTesting.Numerics.Tests;

public class AdvancedModalIdentifierTests
{
    internal static FrequencyResponse Fixture(double[] frequencies, double scale = 1, double noise = 0)
    {
        var random = new Random(71);
        return new(Enumerable.Range(0, 1001).Select(i =>
        {
            var f = 10 + i * .49; var h = new Complex(1e-9, 0);
            for (var j = 0; j < frequencies.Length; j++) h += new FittedMode(frequencies[j], .008 + .001 * j, 1e-7 / (j+1)).ResponseAt(f);
            h += noise * 1e-7 * new Complex(random.NextDouble() - .5, random.NextDouble() - .5);
            return new FrfSample(f, h * scale);
        }), FrfUnit.MetresPerNewton, UnitOrigin.Derived, "test analytic receptance");
    }
    [Theory]
    [InlineData(0)]
    [InlineData(.001)]
    public void IdentifiesMoreThanFourModesAndReconstructs(double noise)
    {
        double[] frequencies = [70, 145, 152, 240, 335, 420];
        var scan = AdvancedModalIdentifier.Scan(Fixture(frequencies, noise: noise), new(10, 500, 4, 24));
        var suggested = AdvancedModalIdentifier.Suggest(scan);
        var selected = scan.Poles.Where(p => suggested.Contains(p.Key)).ToArray();
        Assert.Equal(frequencies.Length, selected.Length);
        foreach (var f in frequencies) Assert.True(selected.Any(p => Math.Abs(p.FrequencyHz - f) < .5), $"Missing {f}: {string.Join(';', selected.Select(p => $"{p.FrequencyHz:F3}/{p.DampingPercent:F3}"))}; {string.Join(';', scan.Orders.Select(o => o.Failure))}");
        var nearest = frequencies.Select(f => selected.MinBy(p => Math.Abs(p.FrequencyHz - f))!.Key);
        var result = AdvancedModalIdentifier.Reconstruct(scan, nearest);
        Assert.InRange(result.RelativeError!.Value, 0, .02);
        for (var j=0; j<frequencies.Length; j++) Assert.InRange(result.SelectedPoles[j].DampingRatio, (.008+.001*j)*.85, (.008+.001*j)*1.15);
    }
    [Fact]
    public void ScalingDoesNotChangePoles()
    {
        var a = AdvancedModalIdentifier.Scan(Fixture([100,200,310]), new(10,500,4,16));
        var b = AdvancedModalIdentifier.Scan(Fixture([100,200,310], 1e6), new(10,500,4,16));
        foreach (var f in new[] {100,200,310})
        {
            var p = a.Poles.Where(p=>p.Consecutive>=2).MinBy(p=>Math.Abs(p.FrequencyHz-f))!;
            var q = b.Poles.Where(p=>p.Consecutive>=2).MinBy(p=>Math.Abs(p.FrequencyHz-f))!;
            Assert.InRange(Math.Abs(p.FrequencyHz-q.FrequencyHz),0,.01);
        }
    }
    [Fact]
    public void RejectsConstantAndHonorsCancellation()
    {
        var flat = new FrequencyResponse(Enumerable.Range(1,200).Select(i=>new FrfSample(i,new Complex(2,0))),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"flat");
        Assert.Throws<ArgumentException>(()=>AdvancedModalIdentifier.Scan(flat,new(1,200,2,10)));
        Assert.Throws<OperationCanceledException>(()=>AdvancedModalIdentifier.Scan(Fixture([100,200]),new(10,500),new CancellationToken(true)));
    }
    [Theory]
    [InlineData(.02)]
    [InlineData(.04)]
    public void SeparatesOverlappingModesAndWeakMode(double damping)
    {
        var input=new FrequencyResponse(Enumerable.Range(0,2001).Select(i=>
        {
            var f=10+i*.245;
            var value=new FittedMode(98,damping,1e-7).ResponseAt(f)+new FittedMode(102,damping,-.8e-7).ResponseAt(f)+new FittedMode(270,.006,1e-9).ResponseAt(f);
            return new FrfSample(f,value);
        }),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"overlap and weak mode");
        var scan=AdvancedModalIdentifier.Scan(input,new(10,500,4,24)); var keys=AdvancedModalIdentifier.Suggest(scan); var modes=scan.Poles.Where(p=>keys.Contains(p.Key)).ToArray();
        foreach(var f in new[]{98d,102,270}) Assert.True(modes.Any(p=>Math.Abs(p.FrequencyHz-f)<.3),$"Missing {f}: {string.Join(',',modes.Select(p=>p.FrequencyHz))}");
        var result=AdvancedModalIdentifier.Reconstruct(scan,new[]{98d,102,270}.Select(f=>modes.MinBy(p=>Math.Abs(p.FrequencyHz-f))!.Key));
        Assert.True(result.RelativeError<.01);
    }
    [Fact]
    public void OutOfBandModesDoNotBecomeInBandCandidates()
    {
        var input=Fixture([4,100,180,900]); var scan=AdvancedModalIdentifier.Scan(input,new(50,400,4,24));
        var keys=AdvancedModalIdentifier.Suggest(scan); var modes=scan.Poles.Where(p=>keys.Contains(p.Key)).ToArray();
        foreach(var f in new[]{100d,180}) Assert.Contains(modes,p=>Math.Abs(p.FrequencyHz-f)<.3);
        Assert.All(scan.Poles,p=>Assert.InRange(p.FrequencyHz,50,400));
        var reconstruction=AdvancedModalIdentifier.Reconstruct(scan,new[]{100d,180}.Select(f=>modes.MinBy(p=>Math.Abs(p.FrequencyHz-f))!.Key));
        Assert.True(reconstruction.RelativeError<.02);
    }
    [Fact]
    public void MidScanCancellationStopsBeforePublishingAndDuplicateRepresentativesAreRejected()
    {
        using var cancel=new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(()=>AdvancedModalIdentifier.Scan(Fixture([100,200]),new(10,500),cancel.Token,new CancelAfterOrder(cancel)));
        var scan=AdvancedModalIdentifier.Scan(Fixture([100,200]),new(10,500));
        var duplicate=scan.Poles.Where(p=>Math.Abs(p.FrequencyHz-100)<.001).TakeLast(2).Select(p=>p.Key).ToArray();
        Assert.Equal(2,duplicate.Length); Assert.Throws<ArgumentException>(()=>AdvancedModalIdentifier.Reconstruct(scan,duplicate));
    }
    private sealed class CancelAfterOrder(CancellationTokenSource cancellation) : IProgress<int>
    { public void Report(int value) { if(value>=8) cancellation.Cancel(); } }
    [Fact]
    public void AllDegenerateOrdersFailAsAnOperationRatherThanReplacingAnExistingScan()
    {
        var input=new FrequencyResponse(Enumerable.Range(0,1001).Select(i=>new FrfSample(400+i*.001,new FittedMode(400.5,.002,1e-6).ResponseAt(400+i*.001))),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"narrow ill-conditioned band");
        var error=Assert.Throws<ArgumentException>(()=>AdvancedModalIdentifier.Scan(input,new(400,401,28,32)));
        Assert.Contains("全部模型阶次",error.Message);
    }
}
