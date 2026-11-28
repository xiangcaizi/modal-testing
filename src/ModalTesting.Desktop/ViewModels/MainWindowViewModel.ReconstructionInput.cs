using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    public string SingleReconstructionError { get; private set; } = "";
    public string SharedReconstructionError { get; private set; } = "";
    public string PolyReconstructionError { get; private set; } = "";

    private static string ReconstructionSelectionError(Action validate)
    {
        try { validate(); return ""; }
        catch (ArgumentException e) { return e.Message; }
    }
    private void RefreshSingleReconstructionInput()
    {
        SingleReconstructionError = !HasAdvancedScan || SingleScanPending ? "" : ReconstructionSelectionError(() =>
            AdvancedModalResult.ValidateSelection(AdvancedModal!, AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key)));
        Changed(nameof(SingleReconstructionError));
    }
    private void RefreshSharedReconstructionInput()
    {
        SharedReconstructionError = AdvancedSharedModal is not { } scan || SharedScanPending ? "" : ReconstructionSelectionError(() =>
            AdvancedModalResult.ValidateSelection(scan.Scan, SharedAdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key)));
        Changed(nameof(SharedReconstructionError));
    }
    private void RefreshPolyReconstructionInput()
    {
        PolyReconstructionError = Polyreference is not { } result || PolySettingsChanged ? "" : ReconstructionSelectionError(() =>
            PolyreferenceReconstruction.ValidateSelection(result.Scan, PolyCandidates.Where(r => r.Included).Select(r => r.Pole.Key)));
        Changed(nameof(PolyReconstructionError));
    }
}
