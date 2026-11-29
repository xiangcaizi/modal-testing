using System.ComponentModel;
using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed class SingleComparisonModel : ModalComparisonModel
{
    public override string Title => "单条模态 · 幅相联动";
    public override string Summary => Source.HasAdvancedReconstruction && Source.AdvancedModal is { } r
        ? $"{r.ResultOrigin} · {r.CurrentParameters.Count} 个模态 · {r.Options.MinimumHz:G7}—{r.Options.MaximumHz:G7} Hz" : "尚无单条频响重构结果。";
    protected override IReadOnlyList<ModalPlotChoice> ResultChoices() => Source.HasAdvancedReconstruction
        ? Source.SingleModalResults.Select(r => new ModalPlotChoice(r.Kind.ToString(), r.Label)).ToArray() : [];
    public override string? SelectedResultKey
    {
        get => Source.SelectedSingleModalResultKind?.ToString();
        set { if (Enum.TryParse<SingleModalResultKind>(value, out var kind)) Source.SelectSingleModalResult(kind); }
    }
    protected override IReadOnlyList<ModalPlotMode> ModeChoices() => Source.CurrentModalParameters.Select(m => new ModalPlotMode(m.Number, m.PoleKey, m.FrequencyHz, m.DampingRatio)).ToArray();
    public override string? SelectedModeKey
    {
        get => Source.SelectedEquivalentPoleKey;
        set => Source.SelectedEquivalentPoleKey = value;
    }
    public override bool CompareOriginal { get => Source.ShowSingleRefinementComparison; set => Source.ShowSingleRefinementComparison = value; }
    public override bool CanCompareOriginal => Source.CanCompareSingleOriginal;
    internal override bool PrepareExport() => Source.PrepareCurrentDynamicsExport();
    public SingleComparisonModel(MainWindowViewModel source) : base(source) { Rebuild(); }
    protected override void SourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Source.CurrentEquivalentParameters)) Rebuild();
        else if (e.PropertyName == nameof(Source.SelectedEquivalentParameter)) UpdateMode();
    }
    protected override ModalPlotSnapshot? Snapshot()
    {
        if (!Source.HasAdvancedReconstruction || Source.AdvancedModal is not { } r || Source.CurrentMeasurement is not { } d) return null;
        return new(d.Id + ":" + r.SourceFingerprint + ":" + r.Options.Method, r.Options.MinimumHz, r.Options.MaximumHz, r.ResultOrigin,
            [new(d, CommonModalSnapshot.Point(d.Response), CommonModalSnapshot.Point(d.Excitation), r.Band, r.CurrentSamples, r.CurrentRelativeError,
                CompareOriginal && CanCompareOriginal ? r.Samples : null)]);
    }
}
