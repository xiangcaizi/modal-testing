using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private RelayCommand? restoreLocalFitSettingsCommand, restoreSharedLocalSettingsCommand;
    public RelayCommand RestoreLocalFitSettingsCommand => restoreLocalFitSettingsCommand ??= new(
        () => RestoreLocalFitSettings(false), () => !IsBusy && LocalFitPending);
    public RelayCommand RestoreSharedLocalSettingsCommand => restoreSharedLocalSettingsCommand ??= new(
        () => RestoreLocalFitSettings(true), () => !IsBusy && SharedLocalFitPending);
    public bool LocalFitPending => LocalFitChanges(false).Count > 0;
    public bool SharedLocalFitPending => LocalFitChanges(true).Count > 0;
    public string LocalFitNotice => LocalFitNoticeText(LocalFitChanges(false));
    public string SharedLocalFitNotice => LocalFitNoticeText(LocalFitChanges(true));
    private static string LocalFitNoticeText(IReadOnlyList<string> changes) => changes.Count == 0 ? "" :
        $"{string.Join("、", changes)}已修改，尚未重新拟合。当前查看、保存和导出仍使用上次计算结果。";

    private sealed record AppliedLocalInput(double Low, double High, double DataLow, double DataHigh,
        IReadOnlyList<double>? Seeds, LocalModalSearchSettings? Search);
    private AppliedLocalInput? AppliedLocalFit(bool common)
    {
        if (common)
        {
            if (!UseSharedLocal || SharedModal is not { Input: var input }) return null;
            return new(input.MinimumHz, input.MaximumHz, input.Channels[0].Samples[0].FrequencyHz,
                input.Channels[0].Samples[^1].FrequencyHz, input.InitialFrequencies, input.SearchSettings);
        }
        if (IsAdvancedAnalysis) return null;
        if (AnalysisJoint is { Fit: var joint }) return new(joint.MinimumFrequencyHz, joint.MaximumFrequencyHz,
            joint.MinimumFrequencyHz, joint.MaximumFrequencyHz, joint.InitialFrequencies, joint.SearchSettings);
        return AnalysisSingle is { } single ? new(single.MinimumFrequencyHz, single.MaximumFrequencyHz,
            single.MinimumFrequencyHz, single.MaximumFrequencyHz, null, single.SearchSettings) : null;
    }
    private IReadOnlyList<string> LocalFitChanges(bool common)
    {
        if (AppliedLocalFit(common) is not { } input) return [];
        var changes = new List<string>();
        if (common && (SharedSource.Kind != SharedModal!.Input.Source ||
            !SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).ToHashSet()
                .SetEquals(SharedModal.Input.Channels.Select(c => c.Definition.Id)))) changes.Add("频响输入");
        if (!Same(common ? SharedMinimum : AnalysisMinimum, input.Low) ||
            !Same(common ? SharedMaximum : AnalysisMaximum, input.High)) changes.Add("拟合频段");
        if (input.Seeds is not null)
        {
            try { if (!ParseLocalSeeds(common ? SharedSeeds : AnalysisSeeds).SequenceEqual(input.Seeds)) changes.Add("初始频率"); }
            catch (ArgumentException) { changes.Add("初始频率"); }
        }
        var defaults = LocalModalSearchSettings.Default(input.DataLow, input.DataHigh, input.Seeds);
        if (!LocalModalBoundsModel.Equivalent((common ? sharedLocalSearch : CurrentAnalysisDraft.SearchSettings) ?? defaults,
                input.Search ?? defaults)) changes.Add("参数范围");
        return changes;
    }
    public bool RestoreLocalFitSettings(bool common)
    {
        if (IsBusy || AppliedLocalFit(common) is not { } input || LocalFitChanges(common).Count == 0) return false;
        if (common)
        {
            var sourceChanged = SharedSource.Kind != SharedModal!.Input.Source;
            sharedSource = MultiSources.Single(s => s.Kind == SharedModal!.Input.Source);
            sharedMinimum = ScanSettingText(input.Low); sharedMaximum = ScanSettingText(input.High);
            sharedSeeds = string.Join(", ", input.Seeds!.Select(ScanSettingText));
            sharedLocalSearch = input.Search?.Snapshot();
            if (sourceChanged) RefreshSharedSelections();
            var ids = SharedModal!.Input.Channels.Select(c => c.Definition.Id).ToHashSet();
            foreach (var row in SharedSelections) row.IsSelected = ids.Contains(row.Id);
            // Restoring inputs must not assert the user's physical measurement conditions.
            foreach (var name in new[] { nameof(SharedSource), nameof(SharedMinimum), nameof(SharedMaximum), nameof(SharedSeeds), nameof(SharedLocalBoundsSummary) }) Changed(name);
            RefreshSharedCommands();
        }
        else
        {
            CurrentAnalysisDraft.Minimum = ScanSettingText(input.Low); CurrentAnalysisDraft.Maximum = ScanSettingText(input.High);
            if (input.Seeds is not null) CurrentAnalysisDraft.Seeds = string.Join(", ", input.Seeds.Select(ScanSettingText));
            CurrentAnalysisDraft.SearchSettings = input.Search?.Snapshot();
            NotifyAnalysisDraft(); RefreshAnalysisInput();
        }
        StatusText = "已恢复上次拟合使用的输入与参数范围。";
        return true;
    }
    private void RefreshLocalFitDraftState()
    {
        foreach (var name in new[] { nameof(LocalFitPending), nameof(SharedLocalFitPending), nameof(LocalFitNotice), nameof(SharedLocalFitNotice) }) Changed(name);
        restoreLocalFitSettingsCommand?.Refresh(); restoreSharedLocalSettingsCommand?.Refresh();
    }
}
