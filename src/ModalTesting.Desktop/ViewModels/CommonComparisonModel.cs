using System.ComponentModel;
using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed class CommonComparisonModel : ModalComparisonModel
{
    private const string LocalResultKey = "local-shared";
    private bool Local => Source.UseSharedLocal;
    public override string Title => "共同模态 · 多频响联动";
    public override string Summary => Local ? Source.SharedSummary : Source.CommonCurrentSummary;
    protected override IReadOnlyList<ModalPlotChoice> ResultChoices() => Local
        ? Source.HasSharedModal ? [new(LocalResultKey, "局部共同拟合")] : [] : Source.HasCommonCurrent
        ? Source.CommonResults.Select(r => new ModalPlotChoice(r.Kind.ToString(), r.Label)).ToArray() : [];
    public override string? SelectedResultKey
    {
        get => Local ? Source.HasSharedModal ? LocalResultKey : null : Source.HasCommonCurrent ? Source.SelectedCommonResultKind?.ToString() : null;
        set { if (!Local && Enum.TryParse<CommonModalResultKind>(value, out var kind)) Source.SelectCommonResult(kind); }
    }
    protected override IReadOnlyList<ModalPlotMode> ModeChoices() => Local ? Source.SharedModes.Select(LocalSharedPresentation.Mode).ToArray()
        : Source.CommonModes.Select(m => new ModalPlotMode(m.Number, m.Key, m.FrequencyHz, m.DampingRatio)).ToArray();
    public override string? SelectedModeKey
    {
        get => Local ? Source.SelectedSharedMode is { } mode ? LocalSharedPresentation.Mode(mode).Key : null : Source.CommonModeKey;
        set
        {
            if (Local)
            {
                if (Source.SharedModes.FirstOrDefault(m => LocalSharedPresentation.Mode(m).Key == value) is { } mode) Source.SelectedSharedMode = mode;
            }
            else if (value is not null) Source.CommonModeKey = value;
        }
    }
    public override bool CompareOriginal { get => !Local && Source.CommonCompareOriginal; set { if (!Local) Source.CommonCompareOriginal = value; } }
    public override bool CanCompareOriginal => !Local && Source.CanCompareCommonOriginal;
    internal override bool PrepareExport() => Local ? Source.PrepareSharedExport() : Source.PrepareCommonExport();
    public CommonComparisonModel(MainWindowViewModel source) : base(source) { Rebuild(); }
    protected override void SourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (Source.IsRestoringCommonPresentation) return;
        if (e.PropertyName == nameof(Source.CommonCurrent) ||
            Local && e.PropertyName == nameof(Source.SharedModal) ||
            !Local && e.PropertyName == nameof(Source.CommonCompareOriginal)) Rebuild();
        else if (e.PropertyName == (Local ? nameof(Source.SelectedSharedMode) : nameof(Source.CommonMode))) UpdateMode();
    }
    protected override ModalPlotSnapshot? Snapshot()
    {
        if (Local) return Source.SharedModal is { } local ? LocalSharedPresentation.CreateSnapshot(local) : null;
        if (Source.CommonCurrent is not { } next) return null;
        var original = CompareOriginal ? Source.CommonOriginalSnapshot : null;
        return new(next.Fingerprint, next.MinimumHz, next.MaximumHz, next.Label,
            next.Channels.Select(c => new ModalPlotChannel(c.Definition, c.Response, c.Excitation, c.Input, c.Samples, c.RelativeError,
                original?.Channels.FirstOrDefault(o => o.Definition.Id == c.Definition.Id)?.Samples)).ToArray());
    }
}
