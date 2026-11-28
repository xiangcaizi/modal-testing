namespace ModalTesting.Storage.Exports;

/// <summary>Shared by the editable export form and the final immutable export snapshot.</summary>
public static class CurveExportValidation
{
    public static string? RangeError(double low, double high, double inputLow, double inputHigh) =>
        !double.IsFinite(low) || !double.IsFinite(high) || low < 0 || low >= high || low < inputLow || high > inputHigh
            ? "导出频段须位于当前输入范围内，且起始频率小于截止频率。" : null;

    public static string? SelectionError(int count, bool hasMissingValues, bool requireComplete) =>
        count is < 2 or > 200000 ? "曲线导出需要 2—200000 个频点。" :
        requireComplete && hasMissingValues ? "所选频段存在无效 H1 频点，FRF 无法表示缺口。请导出 CSV 保留空值，或选择连续有效频段。" : null;
}
