using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    public CandidateGuidance? SingleCandidateNextStep
    {
        get
        {
            if (AdvancedModal is not { } scan || AdvancedCandidate is not { } row) return null;
            var previous = row.Pole.PreviousIndex is { } index
                ? scan.CandidateReview?.Evidence.FirstOrDefault(e => e.PoleKey == $"{row.Pole.Order - 2}:{index}") : null;
            return CandidateGuidance.Create(row.Pole, row.SingleReview, previous,
                scan.CandidateReview?.Data.Options.NoiseAssumptionsConfirmed == true, scan.Options.StableTransitions);
        }
    }

    public string SingleCandidateSelectionState => AdvancedCandidate is not { } row ? "请选择候选。" :
        $"待重构选择：{(row.Included ? "已勾选" : "未勾选")} · 已提交重构：" +
        (AdvancedModal?.Selected.Any(p => p.PoleKey == row.Pole.Key) == true ? "包含此候选" :
            AdvancedModal?.Selected.Count > 0 ? "未包含此候选" : "尚无结果") + "。";
    public bool CanFollowSingleCandidate => !IsBusy && HasAdvancedScan && SingleCandidateNextStep is { } advice &&
        (advice.Step != CandidateNextStep.Review || !SingleScanPending);
    public bool CanCompareSinglePolicies => !IsBusy && HasAdvancedScan && AdvancedCandidate is not null && AdvancedModal?.CandidateReview is not null;

    private void NotifyCandidateGuidance()
    {
        Changed(nameof(SingleCandidateNextStep)); Changed(nameof(SingleCandidateSelectionState));
        Changed(nameof(CanFollowSingleCandidate)); Changed(nameof(CanCompareSinglePolicies));
    }
}
