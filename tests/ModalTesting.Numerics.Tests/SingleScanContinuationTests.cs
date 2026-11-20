using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;
public sealed class SingleScanContinuationTests
{
    [Fact]
    public void ContinuationCompletesBoundaryEvidenceWithoutReplacingCommittedScience()
    {
        var m = NoisySharedFixture.Create(.001)[1]; var scan = AdvancedModalIdentifier.Scan(m.Data.Frf!, new(20, 400, 4, 20));
        scan = AdvancedModalIdentifier.AssessSingleCandidates(scan, m.Data.SignalTransfer, new());
        scan = AdvancedModalIdentifier.Reconstruct(scan, AdvancedModalIdentifier.Suggest(scan));
        scan = SharedModalRefiner.RefineSingle(scan, m.Data.SignalTransfer, SharedRefinementWeighting.H1OutputNoise, true);
        scan = AdvancedModalIdentifier.AssessSingleCandidates(scan, m.Data.SignalTransfer, new(NoiseAssumptionsConfirmed: true));
        Assert.Equal(2, AdvancedModalIdentifier.Suggest(scan).Count);
        var before = JsonSerializer.Serialize(scan.CandidateReview!.Data);
        var result = AdvancedModalIdentifier.ContinueSingleScan(scan, m.Data.SignalTransfer);
        Assert.Equal(22, result.Options.MaximumOrder); Assert.Equal(4, AdvancedModalIdentifier.Suggest(result).Count);
        Assert.Equal(scan.Poles, result.Poles.Take(scan.Poles.Count)); Assert.Equal(scan.Selected, result.Selected); Assert.Equal(scan.Samples, result.Samples);
        Assert.Equal(JsonSerializer.Serialize(scan.Refinement!.Data), JsonSerializer.Serialize(result.Refinement!.Data));
        Assert.Equal(before, JsonSerializer.Serialize(scan.CandidateReview.Data));
        Assert.Equal(JsonSerializer.Serialize(scan.CandidateReview.Data.Estimates), JsonSerializer.Serialize(result.CandidateReview!.Data.Estimates.Take(scan.Orders.Count)));
        Assert.Equal(scan.Options with { MaximumOrder = 22 }, result.Options);
    }
    [Fact]
    public void CancellationMissingReviewAndNonfrontierCannotPublishContinuation()
    {
        var m = NoisySharedFixture.Create(.001)[1]; var raw = AdvancedModalIdentifier.Scan(m.Data.Frf!, new(20, 400, 4, 20));
        Assert.False(new SingleScanDiagnostics(raw).CanContinue);
        Assert.Throws<ArgumentException>(() => AdvancedModalIdentifier.ContinueSingleScan(raw, m.Data.SignalTransfer));
        var strict = AdvancedModalIdentifier.AssessSingleCandidates(raw, m.Data.SignalTransfer, new()); Assert.False(new SingleScanDiagnostics(strict).CanContinue);
        var scan = AdvancedModalIdentifier.AssessSingleCandidates(strict, m.Data.SignalTransfer, new(NoiseAssumptionsConfirmed: true));
        using var cancel = new CancellationTokenSource();
        Assert.ThrowsAny<OperationCanceledException>(() => AdvancedModalIdentifier.ContinueSingleScan(scan, m.Data.SignalTransfer, cancel.Token, new Stop(cancel)));
        Assert.Equal(20, scan.Options.MaximumOrder); Assert.Equal(9, scan.Orders.Count);
    }
    [Fact]
    public void ReplayedPrefixMismatchAndWrongSourceAreRejected()
    {
        var m = NoisySharedFixture.Create(.001)[1]; var scan = AdvancedModalIdentifier.AssessSingleCandidates(AdvancedModalIdentifier.Scan(m.Data.Frf!, new(20, 400, 4, 20)), m.Data.SignalTransfer, new(NoiseAssumptionsConfirmed: true));
        var changed = new AdvancedModalResult(scan.Input, scan.Options, scan.Orders.Select(o => o.Order == 4 ? o with { EffectiveRank = 0 } : o), transfer: m.Data.SignalTransfer, candidateReview: scan.CandidateReview!.Data);
        Assert.Throws<ArgumentException>(() => AdvancedModalIdentifier.ContinueSingleScan(changed, m.Data.SignalTransfer));
        Assert.Throws<ArgumentException>(() => AdvancedModalIdentifier.ContinueSingleScan(scan, NoisySharedFixture.Create(.001, 99)[1].Data.SignalTransfer));
    }
    [Fact]
    public void DiagnosticsDescribeEveryChainWithoutInventingPhysicalModeCount()
    {
        var m = NoisySharedFixture.Create(.01)[1]; var scan = AdvancedModalIdentifier.AssessSingleCandidates(AdvancedModalIdentifier.Scan(m.Data.Frf!, new(20, 400, 4, 20)), m.Data.SignalTransfer, new());
        var d = new SingleScanDiagnostics(scan);
        Assert.Equal(scan.Poles.Count, d.Chains.Sum(c => c.CandidateCount)); Assert.DoesNotContain(d.Chains, c => c.Stage == "满足推荐");
        Assert.Contains(d.Chains, c => c.Stage == "质量条件未连续通过"); Assert.Contains(d.Chains, c => c.Stage == "跨阶稳定不足");
        Assert.Equal(d.Chains.Count, SingleScanDiagnostics.ChainRoots(scan).Values.Distinct().Count());
        var broken = new SingleScanDiagnostics(new(scan.Input, scan.Options, scan.Orders, transfer: m.Data.SignalTransfer,
            candidateReview: scan.CandidateReview!.Data with { Estimates = scan.CandidateReview.Data.Estimates.Select(e => e.Order == 20 ? new SingleOrderEstimate(20, "受控失败", [], 0, 0) : e).ToArray() }));
        Assert.True(broken.FailedEstimates > 0); Assert.False(broken.CanContinue);
    }
    private sealed class Stop(CancellationTokenSource c) : IProgress<int> { public void Report(int value) => c.Cancel(); }
}
