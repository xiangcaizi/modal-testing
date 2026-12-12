using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

internal static class SignalTimePlots
{
    public static void ConfigureTracker(LineSeries series, string unit, bool relativeToTrigger = false)
    {
        // Envelope points retain original sample positions. Do not invent values between them.
        series.CanTrackerInterpolatePoints = false;
        series.TrackerFormatString = "{0}\n" + (relativeToTrigger ? "相对触发时间" : "记录时间") +
            ": {2:G12} s\n幅值: {4:G12} " + unit;
    }
}
