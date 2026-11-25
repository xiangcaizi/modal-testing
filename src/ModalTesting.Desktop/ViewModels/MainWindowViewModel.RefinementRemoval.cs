using ModalTesting.Core.Models;
namespace ModalTesting.Desktop.ViewModels;
public sealed partial class MainWindowViewModel
{
    private void ClearRealRefinement()=>RemoveRefinement(real:true);
    private void ClearComplexRefinement()=>RemoveRefinement(real:false);
    private void RemoveRefinement(bool real)
    {
        if(IsBusy||SingleScanPending||SingleSelectionPending||AdvancedModal is not { } r || (real?!HasRealModal:!HasSingleRefinement))return;
        var drafts=CaptureRefinementDrafts();
        var removedKind=real?SingleModalResultKind.RealModal:SingleModalResultKind.ComplexRefinement;
        RestoreAdvanced(new(r.Input,r.Options,r.Orders,r.Selected,r.UpperResidual,r.LowerResidual,real?r.Refinement?.Data:null,CurrentSignalTransfer,r.CandidateReview?.Data,real&&r.RefinementAdopted,real?null:r.RealModal?.Data,
            r.CurrentResult==removedKind?SingleModalResultKind.Original:r.CurrentResult));
        // Removing one model must not discard the other's editable settings or calculated result.
        RestoreRefinementDrafts(drafts,restoreReal:!real,restoreComplex:real);
        RefreshAnalysisState();MarkProjectChanged();ErrorMessage="";StatusText=real?"已移除实模态精修；原重构和复数精修保留。":"已移除复数精修；原重构和实模态精修保留。";
    }
}
