using System.Numerics;

namespace ModalTesting.Core.Models;

public sealed partial class CommonModalSnapshot
{
    private static CommonModalSnapshot FromSharedReal(AdvancedSharedModalResult result)
    {
        var fit = result.RealRefinement ?? throw new ArgumentException("尚无共同实模态精修结果。");
        var order = Enumerable.Range(0, fit.Data.Poles.Count).OrderBy(i => fit.Data.Poles[i].FrequencyHz).ToArray();
        var channels = result.Input.Channels.Select((c, i) => new CommonModalChannel(c.Definition,
            Point(c.Definition.Response), Point(c.Definition.Excitation), "测量方向（保留正负号）", c.Samples,
            fit.Samples[i], fit.RelativeErrors[i], order.Select((j, n) =>
            {
                var r = fit.Data.Channels[i].Residues[j];
                return new CommonModalContribution(n + 1, new(r.Real, r.Imaginary), -2 * fit.Data.Poles[j].Pole.Imaginary * r.Imaginary);
            }).ToArray(), fit.Data.Channels[i].UpperResidual, fit.Data.Channels[i].LowerResidual)).ToArray();
        var drive = Array.FindIndex(channels, c => IsDrivingPoint(c.Definition));
        var modes = new List<CommonModalParameter>();
        var components = new List<CommonModalComponent>();
        foreach (var j in order)
        {
            var p = fit.Data.Poles[j]; var number = modes.Count + 1; var w = 2 * Math.PI * p.FrequencyHz;
            // The fit and transfer equivalents retain measured signs. Shape scaling uses positive coordinates.
            var a = channels.Select(c => c.Contributions[number - 1].RealCoefficient!.Value *
                SharedModalInput.Sign(c.Definition.Response.Direction) * SharedModalInput.Sign(c.Definition.Excitation.Direction)).ToArray();
            var maximum = a.Max(Math.Abs);
            var anchor = drive >= 0 && a[drive] > maximum * 1e-10 ? drive :
                Enumerable.Range(0, a.Length).OrderByDescending(i => Math.Abs(a[i])).ThenBy(i => channels[i].Response, StringComparer.Ordinal).First();
            var calibrated = drive >= 0 && anchor == drive && a[drive] > maximum * 1e-10;
            double? mass = calibrated ? Finite(1 / a[drive]) : null;
            var damping = mass is { } m ? Finite(2 * p.DampingRatio * w * m) : null;
            var stiffness = mass is { } mk ? Finite(w * w * mk) : null;
            if (mass is null || damping is null || stiffness is null) { mass = null; damping = null; stiffness = null; calibrated = false; }
            var reference = PositivePoint(channels[anchor].Definition.Response);
            var normalization = calibrated
                ? "驱动点分量 +1；正坐标实模态假设下的测点等效 m/c/k，与参与分量配套使用"
                : drive < 0 ? "缺少驱动点响应：仅相对实分量；共同 m/c/k 未确定，逐频响传递等效值另列"
                : "驱动点贡献非正、接近零或换算溢出：共同 m/c/k 未确定；仅相对实分量";
            modes.Add(new(number, p.OriginalKey, p.FrequencyHz, p.DampingRatio, mass, damping, stiffness, reference, normalization));
            for (var i = 0; i < channels.Length; i++)
                components.Add(new(number, PositivePoint(channels[i].Definition.Response), reference,
                    new Complex(maximum == 0 ? 0 : a[i] / a[anchor], 0)));
        }
        var stop = fit.Data.Stop switch { SharedRefinementStop.Converged => "满足数值停止条件", SharedRefinementStop.NoProgress => "未找到进一步下降", _ => "达到迭代上限" };
        var review = $"{fit.Data.Iterations} 次迭代 · {stop} · 加权相对误差 {fit.AfterWeightedError:P4}。实数贡献联合拟合，未重新扫描稳定性。";
        if (fit.RelativeErrors.Any(e => e > .10)) review += " 部分响应误差超过 10%，需复核。";
        if (modes.Any(m => m.MassKg is null)) review += " 部分共同 m/c/k 未确定；见归一化说明，逐频响等效值仍可导出。";
        return new(CommonModalResultKind.RealModal, result.Input.Fingerprint, fit.Data.Algorithm,
            result.Input.Options.MinimumHz, result.Input.Options.MaximumHz, modes, channels, components, review,
            new(fit.Data.SearchSettings!.SeedSource == ComplexModalSeedSource.PreviousComplex ? "previous" : "original",
                fit.Data.Iterations, fit.Data.Stop, fit.Data.InitialWeightedError, fit.AfterWeightedError, fit.Boundaries));
    }

    private static bool IsDrivingPoint(MeasurementDefinition d) =>
        string.Equals(d.Response.Code, d.Excitation.Code, StringComparison.OrdinalIgnoreCase) &&
        SharedModalInput.Axis(d.Response.Direction) == SharedModalInput.Axis(d.Excitation.Direction) &&
        (d.Response.XMetres is null || d.Excitation.XMetres is null ||
            (d.Response.XMetres, d.Response.YMetres, d.Response.ZMetres) == (d.Excitation.XMetres, d.Excitation.YMetres, d.Excitation.ZMetres));

    public static double? Finite(double value) => double.IsFinite(value) ? value : null;
}
