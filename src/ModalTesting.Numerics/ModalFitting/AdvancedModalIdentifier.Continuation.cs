using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;

namespace ModalTesting.Numerics.ModalFitting;
public static partial class AdvancedModalIdentifier
{
    /// <summary>Append one even order when boundary evidence is incomplete. Thresholds and committed models stay fixed.</summary>
    public static AdvancedModalResult ContinueSingleScan(AdvancedModalResult baseline, SignalTransferInput? transfer,
        CancellationToken token = default, IProgress<int>? progress = null)
    {
        token.ThrowIfCancellationRequested();
        var diagnostics = new SingleScanDiagnostics(baseline);
        if (!diagnostics.CanContinue) throw new ArgumentException(diagnostics.ContinuationUnavailable);
        _ = new ModalRefinementInput(baseline, transfer);
        var scanned = Scan(baseline.Input, baseline.Options with { MaximumOrder = baseline.Options.MaximumOrder + 2 }, token, progress);
        // Replayed prefix must agree with saved science before extending it; never silently replace historical poles.
        if (!scanned.Poles.Take(baseline.Poles.Count).SequenceEqual(baseline.Poles) ||
            !scanned.Orders.Take(baseline.Orders.Count).Zip(baseline.Orders).All(p => p.First.EffectiveRank == p.Second.EffectiveRank && p.First.ExcludedPoles == p.Second.ExcludedPoles && p.First.Failure == p.Second.Failure && p.First.VectorFitting == p.Second.VectorFitting && p.First.Poles.SequenceEqual(p.Second.Poles)))
            throw new ArgumentException("现有扫描与当前求解器复算不一致；请保留版本后完整重新扫描。");
        var order = scanned.Orders[^1]; SingleOrderEstimate estimate;
        try
        {
            if (order.Failure is { } failure) throw new ArgumentException(failure);
            if (order.Poles.Count == 0) throw new ArgumentException("新增阶次没有有效极点。");
            var fit = Reconstruct(scanned, order.Poles.Select(p => p.Key), token);
            estimate = new(order.Order, null, fit.Selected, fit.UpperResidual, fit.LowerResidual);
        }
        catch (Exception e) when (e is ArgumentException or MathNet.Numerics.NonConvergenceException or ArithmeticException)
        { estimate = new(order.Order, e.Message.Length > 500 ? e.Message[..500] : e.Message, [], 0, 0); }
        token.ThrowIfCancellationRequested();
        var prior = baseline.CandidateReview!.Data;
        var result = new AdvancedModalResult(baseline.Input, scanned.Options, scanned.Orders, baseline.Selected, baseline.UpperResidual, baseline.LowerResidual,
            baseline.Refinement?.Data, transfer, prior with { Estimates = [..prior.Estimates, estimate] }, baseline.RefinementAdopted, baseline.RealModal?.Data, baseline.CurrentResult);
        token.ThrowIfCancellationRequested(); return result;
    }
}
