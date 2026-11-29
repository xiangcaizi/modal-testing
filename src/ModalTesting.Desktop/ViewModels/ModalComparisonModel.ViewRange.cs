using System.Globalization;

namespace ModalTesting.Desktop.ViewModels;

public abstract partial class ModalComparisonModel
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

    private string ValidateViewRange(out double minimum, out double maximum)
    {
        minimum = maximum = 0;
        if (!double.TryParse(viewMinimum, NumberStyles.Float, CultureInfo.InvariantCulture, out minimum) || !double.IsFinite(minimum))
            return "起始频率请输入有限数值。";
        if (!double.TryParse(viewMaximum, NumberStyles.Float, CultureInfo.InvariantCulture, out maximum) || !double.IsFinite(maximum))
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
        ApplyViewRangeCommand.Refresh(); LocateModeCommand.Refresh(); PreviousViewCommand.Refresh();
    }
    private void ReleaseLinkedPlots()
    {
        if (linked is null) return;
        linked.RangeChanged -= ViewRangeChanged;
        linked.Dispose(); linked = null;
    }
}
