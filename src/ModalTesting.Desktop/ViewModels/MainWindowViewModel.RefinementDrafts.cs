using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    // Keep unfinished text verbatim. Applied result settings remain the sole source for saving/exporting fits.
    private sealed record RefinementDrafts(Guid? MeasurementId, string? Fingerprint, string[] PoleKeys,
        IReadOnlyList<RealModalBoundRow> RealRows, RealModalSeedSource RealSource,
        string RealPercent, string RealLow, string RealHigh, string RealDefaultsError, RealModalBasisOption Basis, bool ReverseForce,
        IReadOnlyList<RealModalBoundRow> ComplexRows, ComplexModalSeedSource ComplexSource,
        string ComplexPercent, string ComplexLow, string ComplexHigh, string ComplexDefaultsError, SharedRefinementWeighting Weighting, bool NoiseConfirmed);

    private RefinementDrafts CaptureRefinementDrafts()=>new(CurrentMeasurement?.Id,AdvancedModal?.SourceFingerprint,
        AdvancedModal?.Selected.Select(p=>p.PoleKey).ToArray()??[],
        RealModalBoundRows,realSeedSource,realFrequencyPercent,realMinimumDampingPercent,realMaximumDampingPercent,realDefaultsError,realModalBasis,realModalReverseForce,
        ComplexBoundRows,complexSeedSource,complexFrequencyPercent,complexMinimumDampingPercent,complexMaximumDampingPercent,complexDefaultsError,complexWeighting,singleNoiseConfirmed);

    private void RestoreRefinementDrafts(RefinementDrafts draft,bool restoreReal=true,bool restoreComplex=true)
    {
        if(draft.MeasurementId!=CurrentMeasurement?.Id || draft.Fingerprint!=AdvancedModal?.SourceFingerprint ||
            !draft.PoleKeys.SequenceEqual(AdvancedModal?.Selected.Select(p=>p.PoleKey)??[]))return;
        if(restoreReal)
        {
            RealModalBoundRows=draft.RealRows;
            realSeedSource=RealModalSeedSources.Any(s=>s.Kind==draft.RealSource)?draft.RealSource:RealModalSeedSource.Original;
            realFrequencyPercent=draft.RealPercent;realMinimumDampingPercent=draft.RealLow;realMaximumDampingPercent=draft.RealHigh;
            realDefaultsError=realSeedSource==draft.RealSource?draft.RealDefaultsError:"";
            realModalBasis=draft.Basis;realModalReverseForce=draft.ReverseForce;
            foreach(var name in new[]{nameof(RealModalBoundRows),nameof(SelectedRealModalSeedSource),nameof(RealModalUseRefinementSeed),
                nameof(RealFrequencyPercent),nameof(RealMinimumDampingPercent),nameof(RealMaximumDampingPercent),nameof(SelectedRealModalBasis),nameof(RealModalReverseForce)})Changed(name);
            NotifyRealModal();
        }
        if(restoreComplex)
        {
            ComplexBoundRows=draft.ComplexRows;
            complexSeedSource=ComplexSeedSources.Any(s=>s.Kind==draft.ComplexSource)?draft.ComplexSource:ComplexModalSeedSource.Original;
            complexFrequencyPercent=draft.ComplexPercent;complexMinimumDampingPercent=draft.ComplexLow;complexMaximumDampingPercent=draft.ComplexHigh;
            complexDefaultsError=complexSeedSource==draft.ComplexSource?draft.ComplexDefaultsError:"";
            complexWeighting=draft.Weighting;singleNoiseConfirmed=draft.NoiseConfirmed;
            foreach(var name in new[]{nameof(ComplexBoundRows),nameof(SelectedComplexSeedSource),nameof(ComplexFrequencyPercent),
                nameof(ComplexMinimumDampingPercent),nameof(ComplexMaximumDampingPercent),nameof(SelectedComplexWeighting),nameof(SingleNoiseConfirmed)})Changed(name);
            NotifyComplexSearch();
        }
    }
}
