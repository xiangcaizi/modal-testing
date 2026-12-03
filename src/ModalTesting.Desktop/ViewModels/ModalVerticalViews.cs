using OxyPlot;
using OxyPlot.Axes;

namespace ModalTesting.Desktop.ViewModels;

// Viewing state only: keep explicit ordinate gestures separate by channel and physical quantity.
internal sealed class ModalVerticalViews : IDisposable
{
    internal sealed record State(object? Identity, Dictionary<(Guid Channel, string Form), (double Minimum, double Maximum)> Ranges);
    private object? identity;
    private readonly Dictionary<(Guid Channel, string Form), (double Minimum, double Maximum)> ranges = [];
    private readonly Dictionary<Axis, (Guid Channel, string Form)> axes = [];
    internal event Action? Changed;

    internal void BeginUpdate(object? input)
    {
        Detach();
        if (input is null || !Equals(identity, input)) ranges.Clear();
        identity = input;
    }
    internal void Attach(Guid channel, string form, PlotModel plot)
    {
        var axis = plot.Axes[1]; var key = (channel, form);
        if (ranges.TryGetValue(key, out var range)) axis.Zoom(range.Minimum, range.Maximum);
        axes.Add(axis, key);
#pragma warning disable CS0618
        axis.AxisChanged += AxisChanged;
#pragma warning restore CS0618
    }
    private void AxisChanged(object? sender, AxisChangedEventArgs e)
    {
        if (sender is not Axis axis || !axes.TryGetValue(axis, out var key)) return;
        if (e.ChangeType == AxisChangeTypes.Reset) ranges.Remove(key);
        else if (double.IsFinite(axis.ActualMinimum) && double.IsFinite(axis.ActualMaximum) && axis.ActualMinimum < axis.ActualMaximum)
            ranges[key] = (axis.ActualMinimum, axis.ActualMaximum);
        Changed?.Invoke();
    }
    internal IEnumerable<(Axis Axis, double Minimum, double Maximum)> ActiveRanges => axes
        .Where(pair => ranges.ContainsKey(pair.Value))
        .Select(pair => (pair.Key, ranges[pair.Value].Minimum, ranges[pair.Value].Maximum));
    internal State Capture() => new(identity, new(ranges));
    internal void Restore(State state)
    {
        if (identity is null || !Equals(identity, state.Identity)) return;
        ranges.Clear();
        foreach (var pair in state.Ranges) ranges.Add(pair.Key, pair.Value);
        foreach (var (axis, key) in axes)
            if (ranges.TryGetValue(key, out var range)) { axis.Zoom(range.Minimum, range.Maximum); axis.PlotModel.InvalidatePlot(false); }
        Changed?.Invoke();
    }
    internal void Reset()
    {
        ranges.Clear();
        foreach (var axis in axes.Keys) { axis.Reset(); axis.PlotModel.InvalidatePlot(false); }
        Changed?.Invoke();
    }
    private void Detach()
    {
#pragma warning disable CS0618
        foreach (var axis in axes.Keys) axis.AxisChanged -= AxisChanged;
#pragma warning restore CS0618
        axes.Clear();
    }
    public void Dispose() { Detach(); ranges.Clear(); identity = null; }
}
