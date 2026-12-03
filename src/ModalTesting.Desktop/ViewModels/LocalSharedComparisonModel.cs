using System.ComponentModel;
using System.Globalization;
using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

// The local solver has one fitted result and relative real shapes; it has no refinement variants.
public sealed class LocalSharedComparisonModel : ModalComparisonModel
{
    private const string ResultKey = "local-shared";
    public override string Title => "局部共同拟合 · 多频响联动";
    public override string Summary => Source.SharedSummary;
    protected override IReadOnlyList<ModalPlotChoice> ResultChoices() => Source.HasSharedModal ? [new(ResultKey, "局部共同拟合")] : [];
    public override string? SelectedResultKey { get => Source.HasSharedModal ? ResultKey : null; set { } }
    protected override IReadOnlyList<ModalPlotMode> ModeChoices() => Source.SharedModes.Select(Mode).ToArray();
    public override string? SelectedModeKey
    {
        get => Source.SelectedSharedMode?.Number.ToString(CultureInfo.InvariantCulture);
        set
        {
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) && Source.SharedModes.FirstOrDefault(m => m.Number == number) is { } mode)
                Source.SelectedSharedMode = mode;
        }
    }
    public override bool CompareOriginal { get => false; set { } }
    public override bool CanCompareOriginal => false;
    internal override bool PrepareExport() => Source.PrepareSharedExport();
    public LocalSharedComparisonModel(MainWindowViewModel source) : base(source) { Rebuild(); }
    protected override void SourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Source.SharedModal)) Rebuild();
        else if (e.PropertyName == nameof(Source.SelectedSharedMode)) UpdateMode();
    }
    protected override ModalPlotSnapshot? Snapshot() => Source.SharedModal is { } result ? CreateSnapshot(result) : null;
    internal static ModalPlotMode Mode(SharedModeRow row) => new(row.Number, row.Number.ToString(CultureInfo.InvariantCulture), row.FrequencyHz, row.Mode.DampingRatio);
    internal static ModalPlotSnapshot CreateSnapshot(SharedModalResult result) => new(result.Input.Fingerprint,
        result.Input.MinimumHz, result.Input.MaximumHz, "局部共同拟合", result.Input.Channels.Select((input, index) =>
            new ModalPlotChannel(input.Definition, CommonModalSnapshot.Point(input.Definition.Response), CommonModalSnapshot.Point(input.Definition.Excitation),
                input.Samples, result.Channels[index].Samples, result.Channels[index].RelativeError)).ToArray());
}
