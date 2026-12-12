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
        Rows = settings.Bounds.Select((b, i) => new RealModalBoundRow(i + 1, b, Changed)).ToArray();
        PropertyChanged?.Invoke(this, new(nameof(Rows))); Changed();
    }
    private void Changed()
    { PropertyChanged?.Invoke(this, new(nameof(Error))); PropertyChanged?.Invoke(this, new(nameof(CanApply))); }
}
