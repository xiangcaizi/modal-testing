using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class VectorFittingIdentifierTests
{
    private static FrequencyResponse Input(double scale = 1) => new(Enumerable.Range(0, 709).Select(i =>
    {
        var f = 23 + i * .25;
        return new FrfSample(f, scale * (new Complex(1e-9, 0) + new FittedMode(27.25, .008, 1e-7).ResponseAt(f)
            + new FittedMode(29.75, .012, -.8e-7).ResponseAt(f) + new FittedMode(89, .015, 2e-8).ResponseAt(f)));
    }), FrfUnit.MetresPerNewton, UnitOrigin.Derived, "known close modes");
    private static ModalScanOptions Options => new(23, 200) { Method = ModalIdentificationMethod.VectorFitting };

    [Fact]
    public void ResolvesKnownCloseModesAndReconstructsTheirComplexResponse()
    {
        var scan = AdvancedModalIdentifier.Scan(Input(), Options);
        var stable = scan.Poles.Where(p => p.Consecutive >= 2).ToArray();
        var keys = new[] { 27.25, 29.75, 89 }.Select(f =>
        {
            var p = stable.MinBy(p => Math.Abs(p.FrequencyHz - f)); Assert.NotNull(p);
            Assert.InRange(Math.Abs(p.FrequencyHz - f), 0, .02); return p.Key;
        }).ToArray();
        var result = AdvancedModalIdentifier.Reconstruct(scan, keys);
        Assert.InRange(result.RelativeError!.Value, 0, .001);
        Assert.Equal(AdvancedModalResult.VectorFittingAlgorithm, result.AlgorithmId);
        Assert.All(scan.Orders.Where(o => o.Failure is null), o => Assert.NotNull(o.VectorFitting));
    }

    [Fact]
    public void AgreesWithFrozenResearchImplementationAtEqualWeights()
    {
        var input = AdvancedModalIdentifierTests.Fixture([70, 145, 152, 240, 335, 420], noise: .001);
        var options = new ModalScanOptions(10, 500, 4, 24);
        var expected = VectorFitExperiment.Scan(input, options, Enumerable.Repeat(1d, 1001).ToArray());
        var actual = AdvancedModalIdentifier.Scan(input, options with { Method = ModalIdentificationMethod.VectorFitting });
        Assert.Equal(expected.Result.Poles, actual.Poles);
        foreach (var order in actual.Orders.Where(o => o.Failure is null))
        {
            var trace = expected.Trace.Single(t => t.Order == order.Order);
            Assert.Equal(trace.BestIteration, order.VectorFitting!.BestIteration);
            Assert.Equal(trace.Steps[trace.BestIteration].Error, order.VectorFitting.RationalRelativeError);
        }
    }

    [Fact]
    public void ScalingAndCancellationDoNotChangeMethodOrPublishPartialResults()
    {
        var a = AdvancedModalIdentifier.Scan(Input(), Options);
        var b = AdvancedModalIdentifier.Scan(Input(-1e6), Options);
        foreach (var f in new[] { 27.25, 29.75, 89 })
        {
            var p = a.Poles.Where(p => p.Consecutive >= 2).MinBy(p => Math.Abs(p.FrequencyHz - f))!;
            var q = b.Poles.Where(p => p.Consecutive >= 2).MinBy(p => Math.Abs(p.FrequencyHz - f))!;
            Assert.InRange(Math.Abs(p.FrequencyHz - q.FrequencyHz), 0, 1e-5);
        }
        using var cts = new CancellationTokenSource();
        Assert.ThrowsAny<OperationCanceledException>(() => AdvancedModalIdentifier.Scan(Input(), Options, cts.Token, new CancelAfterOrder(cts)));
        Assert.ThrowsAny<OperationCanceledException>(() => AdvancedModalIdentifier.Scan(Input(), Options, new(true)));
        Assert.Throws<ArgumentException>(() => AdvancedModalIdentifier.Scan(Input(), Options with { Method = (ModalIdentificationMethod)99 }));
    }

    [Fact]
    public void SavedVfMustHaveItsOwnValidDiagnosticsAndCannotMasqueradeAsLscf()
    {
        var result = AdvancedModalIdentifier.Scan(Input(), Options);
        Assert.Throws<ArgumentException>(() => new AdvancedModalResult(result.Input, result.Options,
            result.Orders.Select(o => o with { VectorFitting = null })));
        Assert.Throws<ArgumentException>(() => new AdvancedModalResult(result.Input, result.Options with { Method = ModalIdentificationMethod.Lscf }, result.Orders));
        Assert.Throws<ArgumentException>(() => new AdvancedModalResult(result.Input, result.Options,
            result.Orders.Select(o => o with { VectorFitting = o.VectorFitting is { } v ? v with { RationalRelativeError = double.NaN } : null })));
    }

    [Fact]
    public void FrequencyBoundaryRetryCanRecoverAnInitiallyOutOfReachMode()
    {
        var input = new FrequencyResponse(Enumerable.Range(0, 601).Select(i =>
        {
            var f = 70 + i * .1;
            return new FrfSample(f, new FittedMode(100, .015, 1e-7).ResponseAt(f));
        }), FrfUnit.MetresPerNewton, UnitOrigin.Derived, "known displaced seed");
        var orders = new[] { 2, 4, 6 }.Select((o, i) => new ModalOrderResult(o, o, o - 2, null,
            [new(o, 0, 90, .02, i == 0 ? PoleStability.New : PoleStability.FrequencyAndDamping,
                i, i == 0 ? null : 0, i == 0 ? null : 0d, i == 0 ? null : 0d)])).ToArray();
        var baseline = AdvancedModalIdentifier.Reconstruct(new(input, new(70, 130, 2, 6), orders), ["6:0"]);
        var result = SharedModalRefiner.RefineSingle(baseline, null, SharedRefinementWeighting.EqualChannel);
        var refined = result.Refinement!;
        Assert.Equal(SharedModalRefinement.SingleExpandedAlgorithm, refined.Data.Algorithm);
        Assert.InRange(refined.Data.Poles[0].FrequencyHz, 99.999, 100.001);
        Assert.InRange(refined.RelativeErrors[0], 0, .0001);
        Assert.Equal(SharedRefinementStop.Converged, refined.Data.Stop);
        Assert.False(result.RefinementAdopted);
        Assert.Equal(baseline.Selected, result.Selected);
        Assert.Throws<ArgumentException>(() => new AdvancedModalResult(input, baseline.Options, baseline.Orders, baseline.Selected,
            baseline.UpperResidual, baseline.LowerResidual, refined.Data with { Algorithm = SharedModalRefinement.SingleAlgorithm }));
    }

    private sealed class CancelAfterOrder(CancellationTokenSource cts) : IProgress<int>
    { public void Report(int value) { if (value >= 6) cts.Cancel(); } }
}
