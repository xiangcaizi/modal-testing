using System.Globalization;
using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private RelayCommand? restoreSingleScanSettingsCommand, restoreCommonScanSettingsCommand;
    public RelayCommand RestoreSingleScanSettingsCommand => restoreSingleScanSettingsCommand ??= new(
        () => RestoreSingleScanSettings(), () => !IsBusy && HasAdvancedScan && SingleScanPending);
    public RelayCommand RestoreCommonScanSettingsCommand => restoreCommonScanSettingsCommand ??= new(
        () => RestoreCommonScanSettings(), () => !IsBusy && CommonScanPending);

    private IReadOnlyList<string> SingleScanDraftChanges()
    {
        if (AdvancedModal is not { Options: var options }) return [];
        var changes = new List<string>();
        if (CandidateRangeChanged(AdvancedCandidateMinimum, AdvancedCandidateMaximum, options.EffectiveDampingRange)) changes.Add("候选阻尼范围");
        if (AdvancedIdentification.Method != options.Method) changes.Add("识别算法");
        if (!Same(AnalysisMinimum, options.MinimumHz) || !Same(AnalysisMaximum, options.MaximumHz)) changes.Add("分析频段");
        if (!SameInteger(AdvancedLowOrder, options.MinimumOrder) || !SameInteger(AdvancedHighOrder, options.MaximumOrder)) changes.Add("扫描阶次");
        if (!Same(AdvancedFrequencyTolerance, options.FrequencyTolerance * 100) || !Same(AdvancedDampingTolerance, options.DampingTolerance * 100)) changes.Add("稳定判据");
        return changes;
    }
    private static string ScanRecoveryNotice(IReadOnlyList<string> changes) =>
        $"{string.Join("、", changes)}已修改。请重新扫描，或恢复已计算的扫描设置；当前仍为上次结果。";
    private static string ScanSettingText(double value) => value.ToString("G17", CultureInfo.InvariantCulture);

    public bool RestoreSingleScanSettings()
    {
        if (IsBusy || !HasAdvancedScan || !SingleScanPending || AdvancedModal is not { Options: var options }) return false;
        // Restore only scan inputs. Reloading the result would overwrite selection and refinement drafts.
        advancedIdentification = ModalIdentificationMethods.Single(m => m.Method == options.Method);
        CurrentAnalysisDraft.Minimum = ScanSettingText(options.MinimumHz);
        CurrentAnalysisDraft.Maximum = ScanSettingText(options.MaximumHz);
        advancedLowOrder = ScanSettingText(options.MinimumOrder); advancedHighOrder = ScanSettingText(options.MaximumOrder);
        advancedFrequencyTolerance = ScanSettingText(options.FrequencyTolerance * 100);
        advancedDampingTolerance = ScanSettingText(options.DampingTolerance * 100);
        RestoreCandidateRange(0, options.DampingRange);
        foreach (var name in new[] { nameof(AdvancedIdentification), nameof(AnalysisMinimum), nameof(AnalysisMaximum),
            nameof(AdvancedLowOrder), nameof(AdvancedHighOrder), nameof(AdvancedFrequencyTolerance), nameof(AdvancedDampingTolerance) }) Changed(name);
        RefreshAnalysisInput(); RefreshAdvancedCommands();
        StatusText = "已恢复上次扫描使用的设置。";
        return true;
    }

    public bool RestoreCommonScanSettings()
    {
        if (IsBusy || !CommonScanPending) return false;
        var matrix = UsePolyreference;
        var ids = (matrix ? Polyreference!.Scan.Input.Measurements.Select(m => m.Definition.Id)
            : AdvancedSharedModal!.Input.Channels.Select(c => c.Definition.Id)).ToHashSet();
        var sourceChanged = sharedSource.Kind != MultiModeSource.ImportedFrf;
        sharedSource = MultiSources[0];
        if (matrix)
        {
            var input = Polyreference!.Scan.Input; var options = Polyreference.Scan.Options;
            RestoreCandidateRange(2, options.DampingRange);
            sharedMinimum = ScanSettingText(input.MinimumHz); sharedMaximum = ScanSettingText(input.MaximumHz);
            polyLowDegree = ScanSettingText(options.MinimumDegree); polyHighDegree = ScanSettingText(options.MaximumDegree);
            polyFrequencyTolerance = ScanSettingText(options.FrequencyTolerance * 100); polyDampingTolerance = ScanSettingText(options.DampingTolerance * 100);
            polyMac = ScanSettingText(options.ParticipationMacMinimum); polyTransitions = ScanSettingText(options.StableTransitions);
            foreach (var name in new[] { nameof(PolyLowDegree), nameof(PolyHighDegree), nameof(PolyFrequencyTolerance),
                nameof(PolyDampingTolerance), nameof(PolyMac), nameof(PolyTransitions) }) Changed(name);
        }
        else
        {
            var options = AdvancedSharedModal!.Input.Options;
            RestoreCandidateRange(1, options.DampingRange);
            sharedMinimum = ScanSettingText(options.MinimumHz); sharedMaximum = ScanSettingText(options.MaximumHz);
            sharedLowOrder = ScanSettingText(options.MinimumOrder); sharedHighOrder = ScanSettingText(options.MaximumOrder);
            sharedFrequencyTolerance = ScanSettingText(options.FrequencyTolerance * 100); sharedDampingTolerance = ScanSettingText(options.DampingTolerance * 100);
            sharedStableTransitions = ScanSettingText(options.StableTransitions);
            foreach (var name in new[] { nameof(SharedLowOrder), nameof(SharedHighOrder), nameof(SharedFrequencyTolerance),
                nameof(SharedDampingTolerance), nameof(SharedStableTransitions) }) Changed(name);
        }
        foreach (var name in new[] { nameof(SharedSource), nameof(SharedMinimum), nameof(SharedMaximum) }) Changed(name);
        if (sourceChanged) RefreshSharedSelections();
        foreach (var row in SharedSelections) row.IsSelected = ids.Contains(row.Id);
        RefreshSharedCommands();
        StatusText = "已恢复上次扫描使用的频响输入与设置。";
        return true;
    }
}
