using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

internal static class CandidateRowFilter
{
    public static IReadOnlyList<AdvancedPoleRow> Apply(IReadOnlyList<AdvancedPoleRow> source, string filter,
        AdvancedPoleRow? focus, bool allOrders, bool shared)
    {
        var rows = source.Where(r => filter == "全部" || (shared ? r.CombinedState : r.SingleState) == filter ||
            r.Included || ReferenceEquals(r, focus)).ToArray();
        if (allOrders) return rows;
        return rows.GroupBy(r => r.ChainKey).SelectMany(g =>
        {
            var retained = g.Where(r => r.Included || ReferenceEquals(r, focus)).ToArray();
            return retained.Length > 0 ? retained : [g.OrderByDescending(r =>
                    (shared ? r.Review?.Status : r.SingleReview?.Status) == SharedCandidateStatus.Recommended)
                .ThenByDescending(r => shared ? r.Review?.RecommendationConsecutive ?? r.Consistency?.Consecutive ?? 0
                    : r.SingleReview?.RecommendationConsecutive ?? 0)
                .ThenByDescending(r => r.Pole.Consecutive).ThenByDescending(r => r.Pole.Order).First()];
        }).OrderBy(r => r.Pole.FrequencyHz).ThenBy(r => r.Pole.Order).ToArray();
    }
}
