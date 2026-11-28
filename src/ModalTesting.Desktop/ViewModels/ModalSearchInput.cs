using System.Globalization;

namespace ModalTesting.Desktop.ViewModels;

// Editable values must round-trip. Scale ordinary decimal percentages before converting to double,
// so 19.9% stays readable without losing the extra digits in a user-defined narrow range.
internal static class ModalSearchInput
{
    internal static string Text(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    internal static double Number(string text, string field) => ModalScanInput.Number(text, field);
    internal static double Ratio(string text, string field)
    {
        var value = Number(text, field);
        if (decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var percent) && (double)percent == value &&
            percent / 100m * 100m == percent) return (double)(percent / 100m);
        return value / 100;
    }
    internal static string PercentText(double ratio)
    {
        if (decimal.TryParse(Text(ratio), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) &&
            (double)value == ratio && Math.Abs(value) <= decimal.MaxValue / 100m)
            return (value * 100m).ToString("G29", CultureInfo.InvariantCulture);
        return Text(ratio * 100);
    }
}
