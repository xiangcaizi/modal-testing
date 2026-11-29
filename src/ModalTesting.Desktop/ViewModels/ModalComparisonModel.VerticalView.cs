using OxyPlot;
using OxyPlot.Axes;
using System.Globalization;

namespace ModalTesting.Desktop.ViewModels;

public abstract partial class ModalComparisonModel
{
    private readonly Dictionary<(Guid Channel, string Form), (double Minimum, double Maximum)> verticalViews = [];
    private readonly Dictionary<Axis, (Guid Channel, string Form)> observedOrdinates = [];

    private void AttachVerticalViews()
    {
        foreach (var card in Cards)
        {
            Attach(card.Channel.Definition.Id, card.Primary, presentation == "幅值 + 相位" ? "幅值" : presentation);
            if (card.Phase is not null) Attach(card.Channel.Definition.Id, card.Phase, "相位");
        }
        UpdateOrdinateMargins();
        void Attach(Guid channel, PlotModel plot, string form)
        {
            var axis = plot.Axes[1]; var key = (channel, form);
            if (verticalViews.TryGetValue(key, out var range)) axis.Zoom(range.Minimum, range.Maximum);
            observedOrdinates.Add(axis, key);
#pragma warning disable CS0618
            axis.AxisChanged += OrdinateChanged;
#pragma warning restore CS0618
        }
    }
    private void OrdinateChanged(object? sender, AxisChangedEventArgs e)
    {
        if (sender is not Axis axis || !observedOrdinates.TryGetValue(axis, out var key)) return;
        if (e.ChangeType == AxisChangeTypes.Reset) verticalViews.Remove(key);
        else if (double.IsFinite(axis.ActualMinimum) && double.IsFinite(axis.ActualMaximum) && axis.ActualMinimum < axis.ActualMaximum)
            verticalViews[key] = (axis.ActualMinimum, axis.ActualMaximum);
        UpdateOrdinateMargins();
    }
    private void UpdateOrdinateMargins()
    {
        var left = 74d;
        foreach (var (axis, key) in observedOrdinates)
        {
            if (!verticalViews.TryGetValue(key, out var range)) continue;
            // Reserve space before rendering; use a finer step than the visible ticks to leave a digit guard.
            var magnitude = Math.Max(Math.Abs(range.Minimum), Math.Abs(range.Maximum));
            var step = (range.Maximum - range.Minimum) / 100;
            var digits = step > 0 && double.IsFinite(step) ? ModalPlotAxis.Precision(magnitude, step, 4) : 17;
            var length = Math.Max(range.Minimum.ToString($"G{digits}", CultureInfo.InvariantCulture).Length,
                range.Maximum.ToString($"G{digits}", CultureInfo.InvariantCulture).Length);
            left = Math.Max(left, 35 + length * axis.PlotModel.DefaultFontSize * .7);
        }
        foreach (var plot in Plots())
        {
            var margin = plot.PlotMargins;
            if (margin.Left == left) continue;
            plot.PlotMargins = new(left, margin.Top, margin.Right, margin.Bottom);
            plot.InvalidatePlot(false);
        }
    }
    private void DetachVerticalViews()
    {
#pragma warning disable CS0618
        foreach (var axis in observedOrdinates.Keys) axis.AxisChanged -= OrdinateChanged;
#pragma warning restore CS0618
        observedOrdinates.Clear();
    }
    private void ResetViewerZoom()
    {
        // Reset applies to the viewing session, including forms currently hidden by the selector.
        verticalViews.Clear();
        ChangeView(() => linked?.Reset());
    }
}
