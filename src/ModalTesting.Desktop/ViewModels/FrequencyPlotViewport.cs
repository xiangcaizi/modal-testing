using OxyPlot;
using OxyPlot.Axes;

namespace ModalTesting.Desktop.ViewModels;

// Viewing range only. Analysis bands and ordinate units belong to their respective models.
internal sealed class FrequencyPlotViewport
{
    private object? identity;
    private (double Minimum, double Maximum)? range;
    private PlotModel[] plots = [];
    private bool updating;
    private Action<(double Minimum, double Maximum)?>? changed;

    internal void Attach(object? input, IEnumerable<PlotModel> charts,
        Action<(double Minimum, double Maximum)?>? onChanged = null)
    {
#pragma warning disable CS0618
        foreach (var plot in plots) plot.Axes[0].AxisChanged -= AxisChanged;
        if (input is null || !Equals(identity, input)) range = null;
        identity = input; plots = charts.ToArray(); changed = onChanged;
        foreach (var plot in plots)
        {
            if (range is { } r) plot.Axes[0].Zoom(r.Minimum, r.Maximum);
            plot.Axes[0].AxisChanged += AxisChanged;
        }
#pragma warning restore CS0618
        if (range is not null) changed?.Invoke(range);
    }

    private void AxisChanged(object? sender, AxisChangedEventArgs e)
    {
        if (updating || sender is not Axis axis) return;
        if (e.ChangeType == AxisChangeTypes.Reset) range = null;
        else if (double.IsFinite(axis.ActualMinimum) && double.IsFinite(axis.ActualMaximum) && axis.ActualMinimum < axis.ActualMaximum)
            range = (axis.ActualMinimum, axis.ActualMaximum);
        else return;
        updating = true;
        try
        {
            foreach (var plot in plots)
            {
                if (ReferenceEquals(plot.Axes[0], axis)) continue;
                if (range is { } r) plot.Axes[0].Zoom(r.Minimum, r.Maximum); else plot.Axes[0].Reset();
                plot.InvalidatePlot(false);
            }
            changed?.Invoke(range);
        }
        finally { updating = false; }
    }

    internal void Reset()
    {
        range = null; updating = true;
        try { foreach (var plot in plots) { plot.ResetAllAxes(); plot.InvalidatePlot(false); } }
        finally { updating = false; }
        changed?.Invoke(null);
    }
}
