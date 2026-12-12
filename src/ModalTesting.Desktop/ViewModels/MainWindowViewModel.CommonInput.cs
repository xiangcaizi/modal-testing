using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private const string ReferenceConfirmationError = "请在“输入与频段”确认固定激励参考及测量条件。";
    private const string MatrixConfirmationError = "请在“输入与频段”的输入组织中确认矩阵测量条件。";
    public string SharedLocalInputError { get; private set; } = "";
    public string CmifInputError { get; private set; } = "";
    public string CommonInputError => UsePolyreference ? PolyInputError : UseSharedAdvanced ? SharedInputError : SharedLocalInputError;
    private RelayCommand? commonInputsCommand;
    public RelayCommand CommonInputsCommand => commonInputsCommand ??= new(() => CommonWorkflowStep = 0, () => !IsBusy);

    private SharedModalInput CreateSharedLocalInput(IEnumerable<Measurement> items, bool includeSearch = true)
    {
        var low = ModalScanInput.Number(SharedMinimum, "起始频率");
        var high = ModalScanInput.Number(SharedMaximum, "截止频率");
        var seeds = SharedSeeds.Split([',', '，', ';', '；', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .Select((text, i) => ModalScanInput.Number(text, $"第 {i + 1} 个初始频率")).ToArray();
        var ids = SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).ToHashSet();
        var input = new SharedModalInput(items.Where(m => ids.Contains(m.Definition.Id)), SharedSource.Kind, low, high, seeds, true, includeSearch ? sharedLocalSearch : null);
        if (!SharedReferenceConfirmed) throw new ArgumentException(ReferenceConfirmationError);
        return input;
    }

    private FrfMatrixInput CreateCommonMatrixInput(IEnumerable<Measurement> items, bool checkConfirmation = true)
    {
        if (SharedSource.Kind != MultiModeSource.ImportedFrf)
            throw new ArgumentException("请先将 H1 加入工程，再选择“当前频响项”作为矩阵输入。");
        var ids = SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).ToHashSet();
        var input = new FrfMatrixInput(items.Where(m => ids.Contains(m.Definition.Id)),
            ModalScanInput.Number(SharedMinimum, "起始频率"), ModalScanInput.Number(SharedMaximum, "截止频率"), true);
        if (checkConfirmation && !MatrixConditionsConfirmed) throw new ArgumentException(MatrixConfirmationError);
        return input;
    }

    private void RefreshSharedLocalInput()
    {
        RefreshLocalFitDraftState();
        // Local H1 conversion is only needed while this method is being edited.
        if (!sharedInitialized || !UseSharedLocal) return;
        try { _ = CreateSharedLocalInput(measurements); SharedLocalInputError = ""; }
        catch (ArgumentException e) { SharedLocalInputError = e.Message; }
        Changed(nameof(SharedLocalInputError)); Changed(nameof(CommonInputError)); FitSharedCommand?.Refresh();
    }
}
