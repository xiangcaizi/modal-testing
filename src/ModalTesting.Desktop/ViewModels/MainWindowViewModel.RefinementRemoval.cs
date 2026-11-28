using ModalTesting.Core.Models;
namespace ModalTesting.Desktop.ViewModels;
public sealed partial class MainWindowViewModel
{
    private void ClearRealRefinement()=>RemoveRefinement(real:true);
    private void ClearComplexRefinement()=>RemoveRefinement(real:false);
    private void RemoveRefinement(bool real)
    {
        if(IsBusy||AdvancedModal is not { } r || (real?!HasRealModal:!HasSingleRefinement))return;
        var drafts=CaptureRefinementDrafts();
        var removedKind=real?SingleModalResultKind.RealModal:SingleModalResultKind.ComplexRefinement;
        AdvancedModal = new(r.Input,r.Options,r.Orders,r.Selected,r.UpperResidual,r.LowerResidual,real?r.Refinement?.Data:null,CurrentSignalTransfer,r.CandidateReview?.Data,real&&r.RefinementAdopted,real?null:r.RealModal?.Data,
            r.CurrentResult==removedKind?SingleModalResultKind.Original:r.CurrentResult);
        // Keep the current scan rows and every draft; only remove the requested calculated fit.
        Changed(nameof(AdvancedModal)); Changed(nameof(AdvancedSummary));
        RestoreSingleRefinement(); RestoreRealModal(); RestoreRefinementDrafts(drafts);
        RefreshAnalysisState(); RefreshExportState(preserveContent: true); MarkProjectChanged();ErrorMessage="";StatusText=real?"已移除实模态精修；原重构、复数精修和待计算设置保留。":"已移除复数精修；原重构、实模态精修和待计算设置保留。";
    }
}
