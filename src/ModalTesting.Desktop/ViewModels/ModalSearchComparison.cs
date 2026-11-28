using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

internal static class ModalSearchComparison
{
    internal static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-11 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));
    internal static bool SameBounds(IReadOnlyList<RealModalBounds> a, IReadOnlyList<RealModalBounds> b) =>
        a.Count == b.Count && a.Zip(b).All(p => p.First.PoleKey == p.Second.PoleKey &&
            Near(p.First.MinimumFrequencyHz, p.Second.MinimumFrequencyHz) && Near(p.First.MaximumFrequencyHz, p.Second.MaximumFrequencyHz) &&
            Near(p.First.MinimumDampingRatio, p.Second.MinimumDampingRatio) && Near(p.First.MaximumDampingRatio, p.Second.MaximumDampingRatio));
    internal static bool Same(ComplexModalSearchSettings a, ComplexModalSearchSettings b) => a.SeedSource == b.SeedSource &&
        Near(a.FrequencyPercent, b.FrequencyPercent) && Near(a.MinimumDampingRatio, b.MinimumDampingRatio) &&
        Near(a.MaximumDampingRatio, b.MaximumDampingRatio) && SameBounds(a.Bounds, b.Bounds);
}
