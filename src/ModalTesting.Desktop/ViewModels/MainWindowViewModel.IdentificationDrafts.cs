using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    // Navigation restores unfinished edits, never substitutes them for a computed result in a saved project.
    private sealed record SingleIdentificationDrafts(Guid? MeasurementId, AdvancedModalResult? Scan,
        ModalIdentificationOption Algorithm, string LowOrder, string HighOrder, string FrequencyTolerance, string DampingTolerance,
        string[] IncludedKeys, string? CandidateKey, bool NoiseConfirmed, string Filter, bool AllOrders,
        string CandidateMinimum, string CandidateMaximum);

    private SingleIdentificationDrafts CaptureSingleIdentificationDrafts() => new(CurrentMeasurement?.Id, AdvancedModal,
        advancedIdentification, advancedLowOrder, advancedHighOrder, advancedFrequencyTolerance, advancedDampingTolerance,
        AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToArray(), advancedCandidate?.Pole.Key,
        singleCandidateNoiseConfirmed, singleCandidateFilter, singleCandidateAllOrders, advancedCandidateMinimum, advancedCandidateMaximum);

    private void RestoreSingleIdentificationDrafts(SingleIdentificationDrafts draft)
    {
        // Candidate keys are meaningful only within the exact scan that supplied these rows.
        if (draft.MeasurementId != CurrentMeasurement?.Id || !ReferenceEquals(draft.Scan, AdvancedModal)) return;
        advancedIdentification = draft.Algorithm;
        advancedLowOrder = draft.LowOrder; advancedHighOrder = draft.HighOrder;
        advancedFrequencyTolerance = draft.FrequencyTolerance; advancedDampingTolerance = draft.DampingTolerance;
        advancedCandidateMinimum = draft.CandidateMinimum; advancedCandidateMaximum = draft.CandidateMaximum;
        Changed(nameof(AdvancedCandidateMinimum)); Changed(nameof(AdvancedCandidateMaximum));
        singleCandidateNoiseConfirmed = draft.NoiseConfirmed;
        singleCandidateFilter = draft.Filter; singleCandidateAllOrders = draft.AllOrders;
        var included = draft.IncludedKeys.ToHashSet();
        changingSingleSelection = true;
        try { foreach (var row in AdvancedRows) row.Included = included.Contains(row.Pole.Key); }
        finally { changingSingleSelection = false; }
        advancedCandidate = AdvancedRows.FirstOrDefault(r => r.Pole.Key == draft.CandidateKey) ?? advancedCandidate;
        foreach (var name in new[] { nameof(AdvancedIdentification), nameof(AdvancedLowOrder), nameof(AdvancedHighOrder),
            nameof(AdvancedFrequencyTolerance), nameof(AdvancedDampingTolerance), nameof(SingleCandidateNoiseConfirmed),
            nameof(SingleCandidateFilter), nameof(SingleCandidateAllOrders), nameof(AdvancedCandidate),
            nameof(AdvancedCandidateDetail), nameof(CandidateSelectionLabel) }) Changed(name);
        NotifySingleCandidateList(); RefreshSingleCandidateDetail(); UpdatePoleHighlight(false); RefreshAdvancedCommands();
    }
}
