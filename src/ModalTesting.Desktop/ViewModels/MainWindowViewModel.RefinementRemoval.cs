using ModalTesting.Core.Models;
namespace ModalTesting.Desktop.ViewModels;
public sealed partial class MainWindowViewModel
{
    private void ClearRealRefinement()=>RemoveRefinement(real:true);
    private void ClearComplexRefinement()=>RemoveRefinement(real:false);
    private void RemoveRefinement(bool real)
    {
        if(IsBusy||SingleScanPending||SingleSelectionPending||AdvancedModal is not { } r || (real?!HasRealModal:!HasSingleRefinement))return;
        var realDraft=RealModalBoundRows;var realSource=realSeedSource;var realPercent=realFrequencyPercent;var realLow=realMinimumDampingPercent;var realHigh=realMaximumDampingPercent;
        var complexDraft=ComplexBoundRows;var complexSource=complexSeedSource;var complexPercent=complexFrequencyPercent;var complexLow=complexMinimumDampingPercent;var complexHigh=complexMaximumDampingPercent;var weight=complexWeighting;var noise=singleNoiseConfirmed;var basis=realModalBasis;var reverse=realModalReverseForce;
        var removedKind=real?SingleModalResultKind.RealModal:SingleModalResultKind.ComplexRefinement;
        RestoreAdvanced(new(r.Input,r.Options,r.Orders,r.Selected,r.UpperResidual,r.LowerResidual,real?r.Refinement?.Data:null,CurrentSignalTransfer,r.CandidateReview?.Data,real&&r.RefinementAdopted,real?null:r.RealModal?.Data,
            r.CurrentResult==removedKind?SingleModalResultKind.Original:r.CurrentResult));
        // Removing one model must not discard the other's editable settings or calculated result.
        if(real)
        {
            ComplexBoundRows=complexDraft;complexSeedSource=complexSource;complexFrequencyPercent=complexPercent;complexMinimumDampingPercent=complexLow;complexMaximumDampingPercent=complexHigh;complexWeighting=weight;singleNoiseConfirmed=noise;Changed(nameof(SingleNoiseConfirmed));
            foreach(var n in new[]{nameof(ComplexBoundRows),nameof(SelectedComplexSeedSource),nameof(ComplexFrequencyPercent),nameof(ComplexMinimumDampingPercent),nameof(ComplexMaximumDampingPercent),nameof(SelectedComplexWeighting)})Changed(n);
        }
        else
        {
            realModalBasis=basis;realModalReverseForce=reverse;Changed(nameof(RealModalNonnegative));Changed(nameof(RealModalReverseForce));
            RealModalBoundRows=realDraft;realSeedSource=realSource==RealModalSeedSource.ComplexRefinement?RealModalSeedSource.Original:realSource;realFrequencyPercent=realPercent;realMinimumDampingPercent=realLow;realMaximumDampingPercent=realHigh;
            foreach(var n in new[]{nameof(RealModalBoundRows),nameof(SelectedRealModalSeedSource),nameof(RealFrequencyPercent),nameof(RealMinimumDampingPercent),nameof(RealMaximumDampingPercent)})Changed(n);
        }
        RefreshAnalysisState();MarkProjectChanged();ErrorMessage="";StatusText=real?"已移除实模态精修；原重构和复数精修保留。":"已移除复数精修；原重构和实模态精修保留。";
    }
}
