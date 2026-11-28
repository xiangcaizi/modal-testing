using System.Globalization;

namespace ModalTesting.Desktop.ViewModels;

// UI text parsing only. Physical limits and algorithm requirements remain in the core models.
internal static class ModalScanInput
{
    public static double Number(string text, string field)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value))
            throw new ArgumentException($"请为“{field}”输入有效数值，小数点用 .。");
        return value;
    }
    public static int Integer(string text, string field)
    {
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            throw new ArgumentException($"请为“{field}”输入有效整数。");
        return value;
    }
}
