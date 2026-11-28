using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private RelayCommand? restoreComplexSettingsCommand, restoreRealSettingsCommand;
    public RelayCommand RestoreComplexSettingsCommand => restoreComplexSettingsCommand ??= new(
        () => RestoreComplexSettings(), () => !IsBusy && HasAdvancedReconstruction && ComplexSettingsPending);
    public RelayCommand RestoreRealSettingsCommand => restoreRealSettingsCommand ??= new(
        () => RestoreRealSettings(), () => !IsBusy && HasAdvancedReconstruction && RealModalSettingsPending && RealSettingsRestoreUnavailable.Length == 0);
    public string RealSettingsRestoreUnavailable => AdvancedModal?.RealModal is { } fit &&
        (fit.Data.SearchSettings?.SeedSource == RealModalSeedSource.ComplexRefinement || fit.Data.SeedSource == "refinement") && !HasSingleRefinement
        ? "上次使用的复数精修初值已移除，无法完整恢复；请选择现有初值再计算。" : "";

    public bool RestoreComplexSettings()
    {
        if (!RestoreComplexSettingsCommand.CanExecute(null)) return false;
        RestoreComplexSearch();
        StatusText = "已恢复上次复数精修使用的设置。";
        return true;
    }
    public bool RestoreRealSettings()
    {
        if (!RestoreRealSettingsCommand.CanExecute(null) || AdvancedModal?.RealModal is not { } fit) return false;
        realModalBasis = RealModalBases.Single(b => b.Kind == fit.Data.Basis);
        realModalReverseForce = fit.Data.ForcePolarity == -1;
        RestoreRealSearch();
        foreach (var name in new[] { nameof(SelectedRealModalBasis), nameof(SelectedRealModalBasisKind), nameof(RealModalReverseForce),
            nameof(RealModalNonnegative), nameof(RealModalConvention), nameof(RealModalVisibleConvention) }) Changed(name);
        StatusText = "已恢复上次实模态精修使用的设置。";
        return true;
    }
}
