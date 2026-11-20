namespace ModalTesting.Core.Models;

public sealed record SingleScanChain(string Key, double FrequencyHz, int CandidateCount, int StableComparisons,
    int RecommendationComparisons, string Stage, bool Frontier, string Reason);

/// <summary>Describes the observed scan only; never claims to count missing physical modes.</summary>
public sealed class SingleScanDiagnostics
{
    public SingleScanDiagnostics(AdvancedModalResult scan)
    {
        var roots = ChainRoots(scan); var reviews = scan.CandidateReview?.Evidence.ToDictionary(e => e.PoleKey);
        Chains = scan.Poles.GroupBy(p => roots[p.Key]).Select(group =>
        {
            var candidates = group.ToArray();
            var representative = candidates.OrderByDescending(p => reviews?.GetValueOrDefault(p.Key)?.Status == SharedCandidateStatus.Recommended)
                .ThenByDescending(p => reviews?.GetValueOrDefault(p.Key)?.RecommendationConsecutive ?? 0).ThenByDescending(p => p.Consecutive).ThenByDescending(p => p.Order).First();
            var review = reviews?.GetValueOrDefault(representative.Key);
            var stable = candidates.Max(p => p.Consecutive);
            var frontier = candidates.Any(p => p.Order == scan.Options.MaximumOrder && reviews?.GetValueOrDefault(p.Key) is { RecommendationConsecutive: > 0 } e && e.RecommendationConsecutive < scan.Options.StableTransitions);
            var stage = review?.Status == SharedCandidateStatus.Recommended ? "满足推荐" : stable < scan.Options.StableTransitions ? "跨阶稳定不足" : reviews is null ? "待质量评估" : "质量条件未连续通过";
            return new SingleScanChain(group.Key, representative.FrequencyHz, candidates.Length, stable, review?.RecommendationConsecutive ?? 0, stage, frontier, review?.Reason ?? "旧扫描只有频率和阻尼跨阶依据；尚无质量复核。");
        }).OrderBy(c => c.FrequencyHz).ToArray();
        FailedOrders = scan.Orders.Count(o => o.Failure is not null);
        FailedEstimates = scan.CandidateReview?.Data.Estimates.Count(e => e.Failure is not null) ?? 0;
        ContinuationUnavailable = scan.CandidateReview is null ? "先评估候选质量。" : !Chains.Any(c => c.Frontier) ? "末阶没有已开始通过质量检查、但连续次数不足的候选。" :
            scan.Options.MaximumOrder >= 32 ? "已达到模型阶次上限 32。" : scan.Band.Count < 4 * (scan.Options.MaximumOrder + 3) ? "频点不足以再增加两个阶次。" : "";
    }
    public IReadOnlyList<SingleScanChain> Chains { get; }
    public int FailedOrders { get; }
    public int FailedEstimates { get; }
    public string ContinuationUnavailable { get; }
    public bool CanContinue => ContinuationUnavailable.Length == 0;
    public static IReadOnlyDictionary<string, string> ChainRoots(AdvancedModalResult scan)
    {
        var roots = new Dictionary<string, string>();
        foreach (var p in scan.Poles) roots[p.Key] = p.PreviousIndex is { } i ? roots[$"{p.Order - 2}:{i}"] : p.Key;
        return roots;
    }
}
