using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private RelayCommand? viewSingleComplexResult, viewSingleRealResult, viewCommonComplexResult, viewCommonRealResult;
    public RelayCommand ViewSingleComplexResultCommand => viewSingleComplexResult ??= SingleResultCommand(SingleModalResultKind.ComplexRefinement);
    public RelayCommand ViewSingleRealResultCommand => viewSingleRealResult ??= SingleResultCommand(SingleModalResultKind.RealModal);
    public RelayCommand ViewCommonComplexResultCommand => viewCommonComplexResult ??= CommonResultCommand(CommonModalResultKind.ComplexRefinement);
    public RelayCommand ViewCommonRealResultCommand => viewCommonRealResult ??= CommonResultCommand(CommonModalResultKind.RealModal);

    private RelayCommand SingleResultCommand(SingleModalResultKind kind) => new(() =>
    {
        if (SelectSingleModalResult(kind)) RequestSingleModalResults();
    }, () => !IsBusy && HasAdvancedReconstruction && SingleModalResults.Any(r => r.Kind == kind));

    private RelayCommand CommonResultCommand(CommonModalResultKind kind) => new(() =>
    {
        if (!SelectCommonResult(kind)) return;
        CommonWorkflowStep = 2;
        requestedCommonFingerprint = CommonCurrent!.Fingerprint;
        requestedCommonMatrix = UsePolyreference;
        requestedCommonResult = kind;
        CommonModalResultsRequested = true;
        Changed(nameof(CommonModalResultsRequested));
    }, () => !IsBusy && HasCommonCurrent && CommonResults.Any(r => r.Kind == kind));

    public bool CommonModalResultsRequested { get; private set; }
    private string? requestedCommonFingerprint;
    private bool requestedCommonMatrix;
    private CommonModalResultKind requestedCommonResult;
    public bool ConsumeCommonModalResultsRequest()
    {
        var requested = CommonModalResultsRequested && CommonCurrent is { } current &&
            current.Fingerprint == requestedCommonFingerprint && UsePolyreference == requestedCommonMatrix &&
            current.Kind == requestedCommonResult;
        CommonModalResultsRequested = false;
        return requested;
    }
}
