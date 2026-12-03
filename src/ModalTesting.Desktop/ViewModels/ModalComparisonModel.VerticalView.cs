using OxyPlot;
using System.Globalization;

namespace ModalTesting.Desktop.ViewModels;

public abstract partial class ModalComparisonModel
{
    private readonly ModalVerticalViews verticalViews = new();

    private void AttachVerticalViews()
    {
        foreach (var card in Cards)
        {
            verticalViews.Attach(card.Channel.Definition.Id, presentation == "幅值 + 相位" ? "幅值" : presentation, card.Primary);
            if (card.Phase is not null) verticalViews.Attach(card.Channel.Definition.Id, "相位", card.Phase);
        }
        UpdateOrdinateMargins();
    }
    private void UpdateOrdinateMargins()
    {
        var left = 74d;
        foreach (var (axis, minimum, maximum) in verticalViews.ActiveRanges)
        {
            // Reserve space before rendering; use a finer step than the visible ticks to leave a digit guard.
            var magnitude = Math.Max(Math.Abs(minimum), Math.Abs(maximum));
            var step = (maximum - minimum) / 100;
            var digits = step > 0 && double.IsFinite(step) ? ModalPlotAxis.Precision(magnitude, step, 4) : 17;
            var length = Math.Max(minimum.ToString($"G{digits}", CultureInfo.InvariantCulture).Length,
                maximum.ToString($"G{digits}", CultureInfo.InvariantCulture).Length);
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
    private void ResetViewerZoom()
    {
        // Reset applies to the viewing session, including forms currently hidden by the selector.
        verticalViews.Reset();
        ChangeView(() => linked?.Reset());
    }
}
