using System.ComponentModel;
using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed class LocalModalBoundsModel : INotifyPropertyChanged
{
    private readonly double low, high;
    private readonly IReadOnlyList<double>? seeds;
    public event PropertyChangedEventHandler? PropertyChanged;
    public LocalModalBoundsModel(double low, double high, IReadOnlyList<double>? seeds, LocalModalSearchSettings? settings)
    {
        this.low = low; this.high = high; this.seeds = seeds?.ToArray();
        SetRows(settings ?? LocalModalSearchSettings.Default(low, high, seeds));
    }
    public string Band => $"使用数据：{low:G8}—{high:G8} Hz" + (seeds is null ? "" : "；初始频率：" + string.Join("、", seeds.Select(f => $"{f:G8} Hz")));
    public IReadOnlyList<RealModalBoundRow> Rows { get; private set; } = [];
    public bool CanApply => Error.Length == 0;
    public string Error { get { try { Read(); return ""; } catch (ArgumentException e) { return e.Message; } } }
    public LocalModalSearchSettings? ReadOverride()
    {
        var result = Read();
        return Equivalent(result, LocalModalSearchSettings.Default(low, high, seeds)) ? null : result;
    }
    internal static bool Equivalent(LocalModalSearchSettings left, LocalModalSearchSettings right) =>
        left.Bounds.SequenceEqual(right.Bounds);
    public LocalModalSearchSettings Read()
    {
        if (Rows.Count != (seeds?.Count ?? 1))
            throw new ArgumentException($"模态数已改为 {seeds?.Count ?? 1} 阶，当前范围仍为 {Rows.Count} 阶。请点击“恢复默认范围”，再逐阶调整。");
        var result = new LocalModalSearchSettings(Rows.Select(r => r.Read()).ToArray());
        result.Validate(low, high, seeds); return result.Snapshot();
    }
    public void Reset() => SetRows(LocalModalSearchSettings.Default(low, high, seeds));
    private void SetRows(LocalModalSearchSettings settings)
    {
        Rows = settings.Bounds.Select((b, i) => new RealModalBoundRow(i + 1, b, Changed, field => ContextError(i, field))).ToArray();
        PropertyChanged?.Invoke(this, new(nameof(Rows))); Changed();
    }
    private void Changed()
    {
        // Adjacent limits share a constraint: editing either endpoint must update both cells.
        foreach (var row in Rows) row.RefreshContextErrors();
        PropertyChanged?.Invoke(this, new(nameof(Error))); PropertyChanged?.Invoke(this, new(nameof(CanApply)));
    }
    private string? ContextError(int index, string field)
    {
        if (index >= Rows.Count) return null;
        var row = Rows[index];
        var frequency = field is nameof(row.MinimumHz) or nameof(row.MaximumHz);
        var damping = field is nameof(row.MinimumDampingPercent) or nameof(row.MaximumDampingPercent);
        if (!frequency && !damping) return null;
        var lower = field is nameof(row.MinimumHz) or nameof(row.MinimumDampingPercent);
        double? Number(string text)
        { try { return ModalSearchInput.Number(text, "范围"); } catch (ArgumentException) { return null; } }
        var value = Number(frequency ? lower ? row.MinimumHz : row.MaximumHz : lower ? row.MinimumDampingPercent : row.MaximumDampingPercent);
        if (value is not { } current) return null;
        var label = frequency ? lower ? "频率下限 (Hz)" : "频率上限 (Hz)" : lower ? "阻尼下限 (%)" : "阻尼上限 (%)";
        string Error(string message) => $"第 {index + 1} 阶 · {label}：{message}";
        if (frequency && (current < low || current > high))
            return Error($"须位于实际拟合频点 {low:G8}—{high:G8} Hz 内。");
        var partner = Number(frequency ? lower ? row.MaximumHz : row.MinimumHz : lower ? row.MaximumDampingPercent : row.MinimumDampingPercent);
        if (partner == current) return Error($"初次拟合的{(frequency ? "频率" : "阻尼")}下限须小于上限。");
        if (!frequency) return null;
        if (seeds is not null && index < seeds.Count && (lower ? current >= seeds[index] : current <= seeds[index]))
            return Error($"初始频率 {seeds[index]:G8} Hz 须位于本阶范围内部。");
        if (lower && index > 0 && Number(Rows[index - 1].MaximumHz) is { } previous && current < previous)
            return Error($"须不小于第 {index} 阶频率上限 {previous:G8} Hz，避免范围重叠。");
        if (!lower && index + 1 < Rows.Count && Number(Rows[index + 1].MinimumHz) is { } next && current > next)
            return Error($"须不大于第 {index + 2} 阶频率下限 {next:G8} Hz，避免范围重叠。");
        return null;
    }
}
