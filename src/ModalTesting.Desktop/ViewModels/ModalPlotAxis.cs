using OxyPlot.Axes;

namespace ModalTesting.Desktop.ViewModels;

/// <summary>Shared signal/modal axis: distinguish adjacent ticks without altering sampled data.</summary>
internal sealed class ModalPlotAxis : LinearAxis
{
    internal int MinimumSignificantDigits { get; init; }
    protected override string FormatValueOverride(double value)
    {
        var magnitude = Math.Max(Math.Abs(ActualMinimum), Math.Abs(ActualMaximum));
        if (!double.IsFinite(value) || !double.IsFinite(magnitude) || magnitude <= 0 ||
            !double.IsFinite(ActualMajorStep) || ActualMajorStep <= 0) return base.FormatValueOverride(value);
        var digits = Precision(magnitude, ActualMajorStep, MinimumSignificantDigits > 0 ? MinimumSignificantDigits : Position is AxisPosition.Bottom or AxisPosition.Top ? 6 : 4);
        return value.ToString($"G{digits}", ActualCulture);
    }
    internal static int Precision(double magnitude, double step, int minimum) =>
        (int)Math.Clamp(1 + Math.Floor(Math.Log10(magnitude)) - Math.Floor(Math.Log10(step)), minimum, 17);
}
