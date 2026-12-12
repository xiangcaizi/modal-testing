using System.Globalization;

namespace ModalTesting.Core.Models;

/// <summary>Post-solve pole acceptance, independent of cross-order stability tolerances.</summary>
public sealed record ModalDampingRange(double MinimumRatio = 0, double MaximumRatio = .2)
{
    public static ModalDampingRange Default { get; } = new();
    public void Validate()
    {
        if (!double.IsFinite(MinimumRatio) || !double.IsFinite(MaximumRatio) || MinimumRatio < 0 ||
            MaximumRatio >= 1 || MaximumRatio <= MinimumRatio)
            throw new ArgumentException("候选阻尼范围需要 0% ≤ 下限 < 上限 < 100%。");
    }
    public bool Contains(double ratio) => double.IsFinite(ratio) && ratio > MinimumRatio && ratio < MaximumRatio;
}

/// <summary>Applied local-fit bounds. Null settings on older results retain the original midpoint policy.</summary>
public sealed record LocalModalSearchSettings(IReadOnlyList<RealModalBounds> Bounds)
{
    public static LocalModalSearchSettings Default(double low, double high, IReadOnlyList<double>? seeds = null)
    {
        var count = seeds?.Count ?? 1;
        return new(Enumerable.Range(0, count).Select(i =>
        {
            var range = seeds is null ? (Low: low, High: high) : MultiModeFitResult.FrequencyBounds(seeds, i, low, high);
            return new RealModalBounds((i + 1).ToString(CultureInfo.InvariantCulture), range.Low, range.High, .0001, .2);
        }).ToArray());
    }
    public void Validate(double low, double high, IReadOnlyList<double>? seeds = null)
    {
        var count = seeds?.Count ?? 1;
        if (Bounds is null || Bounds.Count != count || count is < 1 or > 4)
            throw new ArgumentException("逐阶搜索范围与当前模态数不一致，请重新设置参数范围。");
        for (var i = 0; i < count; i++)
        {
            var b = Bounds[i];
            try
            {
                if (b is null || b.PoleKey != (i + 1).ToString(CultureInfo.InvariantCulture)) throw new ArgumentException("模态序号不一致。");
                b.Validate();
                if (b.MinimumFrequencyHz < low || b.MaximumFrequencyHz > high)
                    throw new ArgumentException($"频率范围须位于实际拟合频点 {low:G8}—{high:G8} Hz 内。");
                if (b.MinimumFrequencyHz >= b.MaximumFrequencyHz)
                    throw new ArgumentException("初次拟合的频率下限须小于上限。");
                if (b.MinimumDampingRatio >= b.MaximumDampingRatio)
                    throw new ArgumentException("初次拟合的阻尼下限须小于上限。");
                if (seeds is not null && (seeds[i] <= b.MinimumFrequencyHz || seeds[i] >= b.MaximumFrequencyHz))
                    throw new ArgumentException($"初始频率 {seeds[i]:G8} Hz 须位于本阶频率搜索范围内部。");
                if (i > 0 && b.MinimumFrequencyHz < Bounds[i - 1].MaximumFrequencyHz)
                    throw new ArgumentException($"频率下限须不小于第 {i} 阶频率上限 {Bounds[i - 1].MaximumFrequencyHz:G8} Hz，避免范围重叠。");
            }
            catch (ArgumentException e) { throw new ArgumentException($"第 {i + 1} 阶：{e.Message}"); }
        }
    }
    public LocalModalSearchSettings Snapshot() => new(Array.AsReadOnly(Bounds.ToArray()));
    public LocalModalSearchSettings ClipToBand(double low, double high) => new(Bounds.Select(b => b with
        { MinimumFrequencyHz = Math.Max(low, b.MinimumFrequencyHz), MaximumFrequencyHz = Math.Min(high, b.MaximumFrequencyHz) }).ToArray());
    public string BoundaryMessage(IReadOnlyList<double> normalized)
    {
        var issues = new List<string>();
        for (var i = 0; i < Bounds.Count; i++)
        {
            var b = Bounds[i];
            void Check(double x, string field, double low, double high, bool log, string unit)
            {
                if (x >= .001 && x <= .999) return;
                var value = log ? Math.Exp(Math.Log(low) + x * (Math.Log(high) - Math.Log(low))) : low + x * (high - low);
                var factor = log ? 100 : 1;
                issues.Add($"第 {i + 1} 阶{field}接近{(x < .001 ? "下限" : "上限")}：当前 {factor * value:G7} {unit}，范围 {factor * low:G7}—{factor * high:G7} {unit}");
            }
            Check(normalized[2 * i], "频率", b.MinimumFrequencyHz, b.MaximumFrequencyHz, false, "Hz");
            Check(normalized[2 * i + 1], "阻尼", b.MinimumDampingRatio, b.MaximumDampingRatio, true, "%");
        }
        return issues.Count == 0 ? "" : "拟合参数触及搜索边界。" + string.Join("；", issues) + "。请在“参数范围”调整后重新拟合。";
    }
}
