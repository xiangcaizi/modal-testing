using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;

namespace ModalTesting.Numerics.ModalFitting;
public static partial class AdvancedModalIdentifier
{
    public static AdvancedModalResult AssessSingleCandidates(AdvancedModalResult scan, SignalTransferInput? transfer,
        SingleCandidateReviewOptions options, CancellationToken token = default, IProgress<int>? progress = null)
    {
        options.Validate(); token.ThrowIfCancellationRequested();
        _ = new ModalRefinementInput(scan, transfer);
        var estimates = new List<SingleOrderEstimate>();
        // Re-evaluation of a saved review changes policy only; do not fit again.
        if (scan.CandidateReview is { } existing) estimates.AddRange(existing.Data.Estimates);
        else foreach (var order in scan.Orders)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (order.Failure is { } failure) throw new ArgumentException(failure);
                if (order.Poles.Count == 0) throw new ArgumentException("本阶无有效极点。");
                var fit = Reconstruct(scan, order.Poles.Select(p => p.Key), token);
                estimates.Add(new(order.Order, null, fit.Selected, fit.UpperResidual, fit.LowerResidual));
            }
            catch (Exception e) when (e is ArgumentException or MathNet.Numerics.NonConvergenceException or ArithmeticException)
            { estimates.Add(new(order.Order, e.Message.Length > 500 ? e.Message[..500] : e.Message, [], 0, 0)); }
            progress?.Report(order.Order);
        }
        token.ThrowIfCancellationRequested();
        var result = new AdvancedModalResult(scan.Input, scan.Options, scan.Orders, scan.Selected, scan.UpperResidual, scan.LowerResidual,
            scan.Refinement?.Data, transfer, new(options, transfer?.Spectrum.Fingerprint, estimates), scan.RefinementAdopted, scan.RealModal?.Data, scan.CurrentResult);
        token.ThrowIfCancellationRequested(); return result;
    }
}
