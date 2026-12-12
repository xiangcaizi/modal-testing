using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private readonly Dictionary<Guid, SingleAnalysisNavigation> savedSingleNavigation = [];

    // Unfinished text is session-only. Each source and fit method has its own editor draft.
    private AnalysisDraft GetAnalysisDraft(MultiModeSource source, AnalysisFitKind method, AnalysisDraft? inherited = null)
    {
        var key = (source, method);
        if (analysisDrafts.TryGetValue(key, out var draft)) return draft;
        var single = method == AnalysisFitKind.Single ? source == MultiModeSource.ImportedFrf ? FitResult : SpectralFit?.Fit : null;
        var joint = method == AnalysisFitKind.Joint && MultiMode?.Source == source ? MultiMode.Fit : null;
        var advanced = method == AnalysisFitKind.Advanced && source == MultiModeSource.ImportedFrf ? AdvancedModal : null;
        var low = single?.MinimumFrequencyHz ?? joint?.MinimumFrequencyHz ?? advanced?.Options.MinimumHz;
        var high = single?.MaximumFrequencyHz ?? joint?.MaximumFrequencyHz ?? advanced?.Options.MaximumHz;
        draft = low is { } minimum && high is { } maximum
            ? new(ScanSettingText(minimum), ScanSettingText(maximum))
            : inherited is not null ? new(inherited.Minimum, inherited.Maximum) { Seeds = inherited.Seeds }
            : source == MultiModeSource.ImportedFrf ? new(StartFrequency, EndFrequency) : new(SpectralFitMinimum, SpectralFitMaximum);
        if (joint is not null) draft.Seeds = string.Join(", ", joint.InitialFrequencies.Select(ScanSettingText));
        draft.SearchSettings = single?.SearchSettings ?? joint?.SearchSettings;
        analysisDrafts[key] = draft;
        return draft;
    }

    private SingleAnalysisNavigation[] SnapshotSingleNavigation() => measurements.Select(measurement =>
    {
        var id = measurement.Definition.Id;
        if (id == CurrentMeasurement?.Id) return new SingleAnalysisNavigation(id, AnalysisSource.Kind, (int)AnalysisMethod.Kind);
        if (measurementDrafts.TryGetValue(id, out var draft)) return new(id, draft.Source.Kind, (int)draft.Method.Kind);
        return savedSingleNavigation.GetValueOrDefault(id);
    }).OfType<SingleAnalysisNavigation>().ToArray();
}
