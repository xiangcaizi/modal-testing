using System.ComponentModel;
using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed class SingleComparisonModel : ModalComparisonModel
{
    public override string Title => "单条模态 · 幅相联动";
    public override string Summary => Source.HasAdvancedReconstruction && Source.AdvancedModal is { } r
        ? $"{r.ResultOrigin} · {r.CurrentParameters.Count} 个模态 · {r.Options.MinimumHz:G7}—{r.Options.MaximumHz:G7} Hz"
        : Source.LocalAnalysisSnapshot is { } local ? $"{local.Label} · {Source.AnalysisRows.Count} 个模态 · {local.MinimumHz:G7}—{local.MaximumHz:G7} Hz" : "尚无单条频响重构结果。";
    protected override IReadOnlyList<ModalPlotChoice> ResultChoices() => Source.HasAdvancedReconstruction
        ? Source.SingleModalResults.Select(r => new ModalPlotChoice(r.Kind.ToString(), r.Label)).ToArray()
        : Source.LocalAnalysisSnapshot is { } local ? [new("LocalFit", local.Label)] : [];
    public override string? SelectedResultKey
    {
        get => Source.HasLocalAnalysisResult ? "LocalFit" : Source.SelectedSingleModalResultKind?.ToString();
        set { if (Source.HasAdvancedReconstruction && Enum.TryParse<SingleModalResultKind>(value, out var kind)) Source.SelectSingleModalResult(kind); }
    }
    protected override IReadOnlyList<ModalPlotMode> ModeChoices() => Source.HasLocalAnalysisResult ? Source.AnalysisRows.Select(MainWindowViewModel.LocalMode).ToArray()
        : Source.CurrentModalParameters.Select(m => new ModalPlotMode(m.Number, m.PoleKey, m.FrequencyHz, m.DampingRatio)).ToArray();
    public override string? SelectedModeKey
    {
        get => Source.HasLocalAnalysisResult ? Source.SelectedLocalAnalysisMode is { } row ? MainWindowViewModel.LocalModeKey(row) : null : Source.SelectedEquivalentPoleKey;
        set
        {
            if (Source.HasLocalAnalysisResult)
            {
                if (Source.AnalysisRows.FirstOrDefault(row => MainWindowViewModel.LocalModeKey(row) == value) is { } row) Source.SelectedLocalAnalysisMode = row;
            }
            else Source.SelectedEquivalentPoleKey = value;
        }
    }
    public override bool CompareOriginal { get => Source.HasAdvancedReconstruction && Source.ShowSingleRefinementComparison; set { if (Source.HasAdvancedReconstruction) Source.ShowSingleRefinementComparison = value; } }
    public override bool CanCompareOriginal => Source.HasAdvancedReconstruction && Source.CanCompareSingleOriginal;
    internal override bool PrepareExport() => Source.HasLocalAnalysisResult ? Source.PrepareLocalAnalysisExport() : Source.PrepareCurrentDynamicsExport();
    public SingleComparisonModel(MainWindowViewModel source) : base(source) { Rebuild(); }
    protected override void SourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (Source.IsRestoringAnalysisPresentation) return;
        if (e.PropertyName is nameof(Source.CurrentEquivalentParameters) or nameof(Source.LocalAnalysisSnapshot)) Rebuild();
        else if (e.PropertyName is nameof(Source.SelectedEquivalentParameter) or nameof(Source.SelectedLocalAnalysisMode)) UpdateMode();
    }
    protected override ModalPlotSnapshot? Snapshot()
    {
        if (Source.HasLocalAnalysisResult) return Source.LocalAnalysisSnapshot;
        if (!Source.HasAdvancedReconstruction || Source.AdvancedModal is not { } r || Source.CurrentMeasurement is not { } d) return null;
        return new(d.Id + ":" + r.SourceFingerprint + ":" + r.Options.Method, r.Options.MinimumHz, r.Options.MaximumHz, r.ResultOrigin,
            [new(d, CommonModalSnapshot.Point(d.Response), CommonModalSnapshot.Point(d.Excitation), r.Band, r.CurrentSamples, r.CurrentRelativeError,
                CompareOriginal && CanCompareOriginal ? r.Samples : null)]);
    }
}
