using System.Globalization;
using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private static bool SameInteger(string text, int expected) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value == expected;
    public bool SharedScanPending => ScanDraftChanges(false).Count > 0;
    public bool CommonScanPending => UsePolyreference ? PolySettingsChanged : ShowSharedAdvanced && SharedScanPending;
    public bool CommonCalculationPending => CommonScanPending || CommonSelectionPending;
    public string CommonScanNotice => CommonScanPending
        ? ScanRecoveryNotice(ScanDraftChanges(UsePolyreference))
        : "";

    private IReadOnlyList<string> ScanDraftChanges(bool matrix)
    {
        if (matrix ? Polyreference is null : AdvancedSharedModal is null) return [];
        var changes = new List<string>();
        var ids = matrix ? Polyreference!.Scan.Input.Measurements.Select(m => m.Definition.Id)
            : AdvancedSharedModal!.Input.Channels.Select(c => c.Definition.Id);
        if (SharedSource.Kind != MultiModeSource.ImportedFrf ||
            !SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).ToHashSet().SetEquals(ids)) changes.Add("频响输入");
        var minimum = matrix ? Polyreference!.Scan.Input.MinimumHz : AdvancedSharedModal!.Input.Options.MinimumHz;
        var maximum = matrix ? Polyreference!.Scan.Input.MaximumHz : AdvancedSharedModal!.Input.Options.MaximumHz;
        if (!Same(SharedMinimum, minimum) || !Same(SharedMaximum, maximum)) changes.Add("分析频段");
        if (matrix)
        {
            var options = Polyreference!.Scan.Options;
            if (CandidateRangeChanged(PolyCandidateMinimum, PolyCandidateMaximum, options.EffectiveDampingRange)) changes.Add("候选阻尼范围");
            if (!SameInteger(PolyLowDegree, options.MinimumDegree) || !SameInteger(PolyHighDegree, options.MaximumDegree)) changes.Add("扫描阶次");
            if (!Same(PolyFrequencyTolerance, options.FrequencyTolerance * 100) || !Same(PolyDampingTolerance, options.DampingTolerance * 100) ||
                !Same(PolyMac, options.ParticipationMacMinimum) || !SameInteger(PolyTransitions, options.StableTransitions)) changes.Add("稳定判据");
        }
        else
        {
            var options = AdvancedSharedModal!.Input.Options;
            if (CandidateRangeChanged(SharedCandidateMinimum, SharedCandidateMaximum, options.EffectiveDampingRange)) changes.Add("候选阻尼范围");
            if (!SameInteger(SharedLowOrder, options.MinimumOrder) || !SameInteger(SharedHighOrder, options.MaximumOrder)) changes.Add("扫描阶次");
            if (!Same(SharedFrequencyTolerance, options.FrequencyTolerance * 100) || !Same(SharedDampingTolerance, options.DampingTolerance * 100) ||
                !SameInteger(SharedStableTransitions, options.StableTransitions)) changes.Add("稳定判据");
        }
        return changes;
    }
}
