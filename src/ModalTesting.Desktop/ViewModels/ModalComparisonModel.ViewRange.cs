using System.Globalization;
using System.Collections;
using System.ComponentModel;

namespace ModalTesting.Desktop.ViewModels;

public abstract partial class ModalComparisonModel : INotifyDataErrorInfo
{
    private string viewMinimum = "", viewMaximum = "";
    private readonly ModalViewHistory viewHistory = new();
    private bool explicitViewChange;
    public string ViewMinimum { get => viewMinimum; set { if (viewMinimum == value) return; viewMinimum = value; Notify(nameof(ViewMinimum)); RefreshViewRange(); } }
    public string ViewMaximum { get => viewMaximum; set { if (viewMaximum == value) return; viewMaximum = value; Notify(nameof(ViewMaximum)); RefreshViewRange(); } }
    public bool HasViewRange => linked is not null && Cards.Count > 0;
    public string ViewRangeError => !HasViewRange ? "" : ValidateViewRange(out _, out _);
    public RelayCommand ApplyViewRangeCommand { get; }
    public RelayCommand LocateModeCommand { get; }
    public RelayCommand PreviousViewCommand { get; }
    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;
    public bool HasErrors => ViewRangeError.Length > 0;
    public IEnumerable GetErrors(string? propertyName) => FieldError(propertyName) is { } error ? new[] { error } : Array.Empty<string>();

    private string? FieldError(string? property)
    {
        if (!HasViewRange || snapshot is not { } input || property is not (nameof(ViewMinimum) or nameof(ViewMaximum))) return null;
        var lower = property == nameof(ViewMinimum);
        var text = lower ? viewMinimum : viewMaximum;
        var label = lower ? "起始频率" : "结束频率";
        if (!ReadFrequency(text, out var value)) return label + "请输入有限数值。";
        if (value < input.MinimumHz || value > input.MaximumHz)
            return $"{label}须在 {input.MinimumHz:R}—{input.MaximumHz:R} Hz 内。";
        // Do not mark a valid endpoint for its partner's malformed or out-of-band value.
        if (ReadFrequency(lower ? viewMaximum : viewMinimum, out var other) && other >= input.MinimumHz && other <= input.MaximumHz &&
            (lower ? value >= other : value <= other)) return "结束频率须大于起始频率。";
        return null;
    }
    private static bool ReadFrequency(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    private string ValidateViewRange(out double minimum, out double maximum)
    {
        minimum = maximum = 0;
        if (!ReadFrequency(viewMinimum, out minimum))
            return "起始频率请输入有限数值。";
        if (!ReadFrequency(viewMaximum, out maximum))
            return "结束频率请输入有限数值。";
        if (minimum >= maximum) return "结束频率须大于起始频率。";
        if (snapshot is { } s && (minimum < s.MinimumHz || maximum > s.MaximumHz))
            return $"查看频段须在 {s.MinimumHz:R}—{s.MaximumHz:R} Hz 内。";
        return "";
    }
    private void ApplyViewRange()
    {
        if (HasViewRange && ValidateViewRange(out var minimum, out var maximum).Length == 0)
            ChangeView(() => linked!.SetRange(minimum, maximum));
    }
    private void LocateMode()
    {
        if (snapshot is not { } s || linked is null || SelectedMode is not { } mode) return;
        var width = linked.Range.High - linked.Range.Low;
        var minimum = Math.Clamp(mode.FrequencyHz - width / 2, s.MinimumHz, Math.Max(s.MinimumHz, s.MaximumHz - width));
        ChangeView(() => linked.SetRange(minimum, Math.Min(s.MaximumHz, minimum + width)));
    }
    private void PreviousView()
    {
        if (linked is not null && viewHistory.Back() is { } range)
            ChangeView(() => linked.SetRange(range.Low, range.High));
    }
    private void ChangeView(Action change)
    {
        viewHistory.BreakGroup(); explicitViewChange = true;
        try { change(); }
        finally { explicitViewChange = false; }
    }
    private void ViewRangeChanged(object? sender, EventArgs e)
    {
        if (linked is not null) viewHistory.Record(linked.Range, group: !explicitViewChange);
        SyncViewRange();
    }
    private void SyncViewRange()
    {
        viewMinimum = linked?.Range.Low.ToString("R", CultureInfo.InvariantCulture) ?? "";
        viewMaximum = linked?.Range.High.ToString("R", CultureInfo.InvariantCulture) ?? "";
        Notify(nameof(ViewMinimum)); Notify(nameof(ViewMaximum)); RefreshViewRange();
    }
    private void RefreshViewRange()
    {
        Notify(nameof(HasViewRange)); Notify(nameof(ViewRangeError));
        ErrorsChanged?.Invoke(this, new(nameof(ViewMinimum)));
        ErrorsChanged?.Invoke(this, new(nameof(ViewMaximum)));
        Notify(nameof(HasErrors));
        ApplyViewRangeCommand.Refresh(); LocateModeCommand.Refresh(); PreviousViewCommand.Refresh();
    }
    private void ReleaseLinkedPlots()
    {
        if (linked is null) return;
        linked.RangeChanged -= ViewRangeChanged;
        linked.Dispose(); linked = null;
    }
}
