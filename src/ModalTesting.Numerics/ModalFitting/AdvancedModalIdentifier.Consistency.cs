using ModalTesting.Core.Models;

namespace ModalTesting.Numerics.ModalFitting;

public static partial class AdvancedModalIdentifier
{
    public static AdvancedSharedModalResult AssessSharedConsistency(AdvancedSharedModalResult scan, SharedConsistencyOptions options,
        CancellationToken token=default, IProgress<int>? progress=null)
    {
        options.Validate(); token.ThrowIfCancellationRequested();var estimates=new List<SharedOrderEstimate>();
        foreach(var order in scan.Scan.Orders)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if(order.Failure is { } failure) throw new ArgumentException(failure);
                if(order.Poles.Count==0) throw new ArgumentException("本阶无有效极点。");
                // All retained poles of this order are fitted simultaneously, never as isolated SDOFs.
                var channels=scan.Channels.Select((c,i)=>
                {
                    token.ThrowIfCancellationRequested();var fit=Reconstruct(c,order.Poles.Select(p=>p.Key),token);
                    return new SharedChannelEstimate(scan.Input.Channels[i].Definition.Id,fit.Selected,fit.UpperResidual,fit.LowerResidual);
                }).ToArray();
                estimates.Add(new(order.Order,null,channels));
            }
            catch(Exception e) when(e is ArgumentException or MathNet.Numerics.NonConvergenceException or ArithmeticException)
            {estimates.Add(new(order.Order,e.Message.Length>500 ? e.Message[..500] : e.Message,[]));}
            progress?.Report(order.Order);
        }
        token.ThrowIfCancellationRequested();
        var consistency=new SharedModalConsistency(scan.Input,scan.Scan,options,estimates);
        token.ThrowIfCancellationRequested();return new(scan.Input,scan.Channels,consistency,scan.Refinement?.Data,scan.CurrentResult,scan.RealRefinement?.Data);
    }

    public static IReadOnlyList<string> SuggestShared(AdvancedSharedModalResult scan)
    {
        if (scan.Consistency?.Review is { } review)
        {
            var candidates = review.Evidence.Where(e => e.Status == SharedCandidateStatus.Recommended).Select(e => e.PoleKey).ToHashSet();
            return Suggest(scan.Scan, p => candidates.Contains(p.Key));
        }
        var evidence=scan.Consistency?.Evidence.ToDictionary(e=>e.PoleKey) ?? throw new ArgumentException("请先计算响应一致性；旧扫描不自动推定已通过。");
        return Suggest(scan.Scan,p=>evidence[p.Key].Consecutive>=scan.Input.Options.StableTransitions);
    }
}
