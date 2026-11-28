using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

internal static class ModalSearchComparison
{
    internal static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-11 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));
    internal static bool SameBounds(IReadOnlyList<RealModalBounds> a, IReadOnlyList<RealModalBounds> b) =>
        a.Count == b.Count && a.Zip(b).All(p => p.First.PoleKey == p.Second.PoleKey &&
            (p.First.MinimumFrequencyHz == p.First.MaximumFrequencyHz) == (p.Second.MinimumFrequencyHz == p.Second.MaximumFrequencyHz) &&
            (p.First.MinimumDampingRatio == p.First.MaximumDampingRatio) == (p.Second.MinimumDampingRatio == p.Second.MaximumDampingRatio) &&
            p.First.MinimumFrequencyHz == p.Second.MinimumFrequencyHz && p.First.MaximumFrequencyHz == p.Second.MaximumFrequencyHz &&
            SameRatio(p.First.MinimumDampingRatio, p.Second.MinimumDampingRatio) && SameRatio(p.First.MaximumDampingRatio, p.Second.MaximumDampingRatio));
    // Allow only floating-point unit-conversion roundoff, never an entire narrow search interval.
    private static bool SameRatio(double a, double b) => a == b || Math.Abs(a - b) <= 2 *
        Math.Max(Math.Abs(Math.BitIncrement(a) - a), Math.Abs(Math.BitIncrement(b) - b));
    internal static bool Same(ComplexModalSearchSettings a, ComplexModalSearchSettings b) => a.SeedSource == b.SeedSource &&
        Near(a.FrequencyPercent, b.FrequencyPercent) && Near(a.MinimumDampingRatio, b.MinimumDampingRatio) &&
        Near(a.MaximumDampingRatio, b.MaximumDampingRatio) && SameBounds(a.Bounds, b.Bounds);
}
