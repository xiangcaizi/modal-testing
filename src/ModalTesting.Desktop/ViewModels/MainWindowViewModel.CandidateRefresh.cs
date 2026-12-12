using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    // Assessment and continuation retain the fitted poles; they must not reload a user's whole workspace.
    private void RefreshSingleCandidateAssessment(AdvancedModalResult result)
    {
        var selected = AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToHashSet();
        var focus = advancedCandidate?.Pole.Key; var drafts = CaptureRefinementDrafts();
        var candidateRange = (advancedCandidateMinimum, advancedCandidateMaximum);
        RestoreAdvanced(result);
        (advancedCandidateMinimum, advancedCandidateMaximum) = candidateRange;
        Changed(nameof(AdvancedCandidateMinimum)); Changed(nameof(AdvancedCandidateMaximum));
        changingSingleSelection = true;
        try { foreach (var row in AdvancedRows) row.Included = selected.Contains(row.Pole.Key); }
        finally { changingSingleSelection = false; }
        advancedCandidate = AdvancedRows.FirstOrDefault(r => r.Pole.Key == focus) ?? advancedCandidate;
        RestoreRefinementDrafts(drafts);
        Changed(nameof(AdvancedCandidate)); Changed(nameof(AdvancedCandidateDetail)); Changed(nameof(CandidateSelectionLabel));
        RefreshSingleCandidateDetail(); UpdatePoleHighlight(false); RefreshAnalysisState();
        RefreshExportState(preserveContent: true);
    }

    private IReadOnlyList<AdvancedPoleRow> CreateSharedCandidateRows(AdvancedSharedModalResult? result, IReadOnlySet<string>? selected = null) =>
        result?.Scan.Poles.OrderBy(p => p.FrequencyHz).ThenBy(p => p.Order).Select(p => new AdvancedPoleRow(p,
            selected?.Contains(p.Key) ?? result.Scan.Selected.Any(r => r.PoleKey == p.Key), RefreshSharedAdvancedCommands,
            result.Consistency?.Evidence.Single(e => e.PoleKey == p.Key), result.Consistency?.Review?.Evidence.Single(e => e.PoleKey == p.Key),
            selectionChanged: SharedPoleSelectionChanged)).ToArray() ?? [];

    private void RefreshSharedCandidateAssessment(AdvancedSharedModalResult result)
    {
        var selected = SharedAdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToHashSet();
        var focus = sharedCandidate?.Pole.Key;
        AdvancedSharedModal = result;
        SharedAdvancedRows = CreateSharedCandidateRows(result, selected); InitializeSharedCandidateChains();
        sharedCandidate = SharedAdvancedRows.FirstOrDefault(r => r.Pole.Key == focus) ?? SharedAdvancedRows.FirstOrDefault();
        SharedAdvancedStabilityPlot = CreateAdvancedStabilityPlot(result.Scan);
        foreach (var name in new[] { nameof(AdvancedSharedModal), nameof(SharedAdvancedRows), nameof(SharedAdvancedStabilityPlot),
            nameof(SharedAdvancedSummary), nameof(SharedAdvancedEvidence) }) Changed(name);
        RefreshSharedConsistencyView(); UpdatePoleHighlight(true); RefreshSharedAdvancedCommands();
        RefreshCommonCurrent(); RefreshExportState(preserveContent: true);
    }
}
