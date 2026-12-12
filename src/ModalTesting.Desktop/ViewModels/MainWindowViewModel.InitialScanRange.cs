using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private string advancedCandidateMinimum = "0", advancedCandidateMaximum = "20";
    private string sharedCandidateMinimum = "0", sharedCandidateMaximum = "20";
    private string polyCandidateMinimum = "0", polyCandidateMaximum = "20";
    public string AdvancedCandidateMinimum { get => advancedCandidateMinimum; set { if (!IsBusy && Set(ref advancedCandidateMinimum, value)) RefreshSingleRefinementCommands(); } }
    public string AdvancedCandidateMaximum { get => advancedCandidateMaximum; set { if (!IsBusy && Set(ref advancedCandidateMaximum, value)) RefreshSingleRefinementCommands(); } }
    public string SharedCandidateMinimum { get => sharedCandidateMinimum; set { if (!IsBusy && Set(ref sharedCandidateMinimum, value)) RefreshSharedAdvancedCommands(); } }
    public string SharedCandidateMaximum { get => sharedCandidateMaximum; set { if (!IsBusy && Set(ref sharedCandidateMaximum, value)) RefreshSharedAdvancedCommands(); } }
    public string PolyCandidateMinimum { get => polyCandidateMinimum; set { if (!IsBusy && Set(ref polyCandidateMinimum, value)) RefreshPolyreferenceCommands(); } }
    public string PolyCandidateMaximum { get => polyCandidateMaximum; set { if (!IsBusy && Set(ref polyCandidateMaximum, value)) RefreshPolyreferenceCommands(); } }
    private static ModalDampingRange? ReadCandidateRange(string low, string high)
    {
        var range = new ModalDampingRange(ModalSearchInput.Ratio(low, "候选阻尼下限 (%)"), ModalSearchInput.Ratio(high, "候选阻尼上限 (%)"));
        range.Validate(); return range == ModalDampingRange.Default ? null : range;
    }
    private static bool CandidateRangeChanged(string low, string high, ModalDampingRange range)
    { try { return (ReadCandidateRange(low, high) ?? ModalDampingRange.Default) != range; } catch (ArgumentException) { return true; } }
    private void RestoreCandidateRange(int method, ModalDampingRange? range)
    {
        range ??= ModalDampingRange.Default;
        var low = ModalSearchInput.PercentText(range.MinimumRatio); var high = ModalSearchInput.PercentText(range.MaximumRatio);
        if (method == 0) { advancedCandidateMinimum = low; advancedCandidateMaximum = high; Changed(nameof(AdvancedCandidateMinimum)); Changed(nameof(AdvancedCandidateMaximum)); }
        else if (method == 1) { sharedCandidateMinimum = low; sharedCandidateMaximum = high; Changed(nameof(SharedCandidateMinimum)); Changed(nameof(SharedCandidateMaximum)); }
        else { polyCandidateMinimum = low; polyCandidateMaximum = high; Changed(nameof(PolyCandidateMinimum)); Changed(nameof(PolyCandidateMaximum)); }
    }
}
