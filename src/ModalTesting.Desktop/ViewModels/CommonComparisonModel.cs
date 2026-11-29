using System.ComponentModel;
using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed class CommonComparisonModel : ModalComparisonModel
{
    public override string Title => "共同模态 · 多频响联动";
    public override string Summary => Source.CommonCurrentSummary;
    protected override IReadOnlyList<ModalPlotChoice> ResultChoices() => Source.HasCommonCurrent
        ? Source.CommonResults.Select(r => new ModalPlotChoice(r.Kind.ToString(), r.Label)).ToArray() : [];
    public override string? SelectedResultKey
    {
        get => Source.HasCommonCurrent ? Source.SelectedCommonResultKind?.ToString() : null;
        set { if (Enum.TryParse<CommonModalResultKind>(value, out var kind)) Source.SelectCommonResult(kind); }
    }
    protected override IReadOnlyList<ModalPlotMode> ModeChoices() => Source.CommonModes.Select(m => new ModalPlotMode(m.Number, m.Key, m.FrequencyHz, m.DampingRatio)).ToArray();
    public override string? SelectedModeKey { get => Source.CommonModeKey; set { if (value is not null) Source.CommonModeKey = value; } }
    public override bool CompareOriginal { get => Source.CommonCompareOriginal; set => Source.CommonCompareOriginal = value; }
    public override bool CanCompareOriginal => Source.CanCompareCommonOriginal;
    internal override bool PrepareExport() => Source.PrepareCommonExport();
    public CommonComparisonModel(MainWindowViewModel source) : base(source) { Rebuild(); }
    protected override void SourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Source.CommonCurrent) or nameof(Source.CommonCompareOriginal)) Rebuild();
        else if (e.PropertyName == nameof(Source.CommonMode)) UpdateMode();
    }
    protected override ModalPlotSnapshot? Snapshot()
    {
        if (Source.CommonCurrent is not { } next) return null;
        var original = CompareOriginal ? Source.CommonOriginalSnapshot : null;
        return new(next.Fingerprint, next.MinimumHz, next.MaximumHz, next.Label,
            next.Channels.Select(c => new ModalPlotChannel(c.Definition, c.Response, c.Excitation, c.Input, c.Samples, c.RelativeError,
                original?.Channels.FirstOrDefault(o => o.Definition.Id == c.Definition.Id)?.Samples)).ToArray());
    }
}
