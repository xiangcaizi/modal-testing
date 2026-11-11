using System.Numerics;

namespace ModalTesting.Core.Models;
public sealed partial class PolyreferenceModalResult
{
    private static void ValidateHistory(FrfMatrixInput input, PolyreferenceScanOptions options, PolyreferenceOrderResult[] orders)
    {
        var known = new Dictionary<string, PolyreferencePole>();
        foreach (var order in orders)
        {
            if (order.Failure is { } failure && (failure.Length == 0 || failure.Length > 2000 || order.EffectiveRank != 0 || order.EquationRelativeError is not null) ||
                order.Failure is null && order.EffectiveRank == 0) throw new ArgumentException("多参考阶次失败状态无效。");
            var used = new HashSet<int>();
            foreach (var p in order.Poles)
            {
                if (!known.TryAdd(p.Key, p) || p.EigenpairResidual > 1e-8 ||
                    p.RepeatedCluster != order.Poles.Any(q => q.Index != p.Index && Complex.Abs(q.Pole - p.Pole) / p.Pole.Magnitude < 1e-5))
                    throw new ArgumentException("多参考极点编号、残差或重复簇标识不一致。");
                if (p.PreviousIndex is { } index)
                {
                    if (!used.Add(index) || !known.TryGetValue($"{p.Degree - 2}:{index}", out var before))
                        throw new ArgumentException("参与稳定比较必须来自相邻次数且一对一匹配。");
                    var df = Math.Abs(p.FrequencyHz - before.FrequencyHz) / before.FrequencyHz;
                    var dz = Math.Abs(p.DampingRatio - before.DampingRatio) / before.DampingRatio;
                    var mac = ParticipationMac(p.Participation, before.Participation);
                    var stable = dz <= options.DampingTolerance && mac >= options.ParticipationMacMinimum && !p.RepeatedCluster && !before.RepeatedCluster;
                    if (df > options.FrequencyTolerance || p.FrequencyChange != df || p.DampingChange != dz || p.ParticipationMac != mac ||
                        p.StableTransitions != (stable ? before.StableTransitions + 1 : 0)) throw new ArgumentException("参与稳定判据与实际极点比较不一致。");
                }
                else if (p.FrequencyChange is not null || p.DampingChange is not null || p.ParticipationMac is not null || p.StableTransitions != 0)
                    throw new ArgumentException("新极点不能携带稳定比较结果。");
            }
        }
        if (orders.All(o => o.Failure is not null)) throw new ArgumentException("不能保存全部次数失败的扫描。");
    }

    public static double ParticipationMac(IReadOnlyList<Complex> a, IReadOnlyList<Complex> b)
    {
        if (a.Count != b.Count || a.Count == 0) throw new ArgumentException("参与向量维度不一致。");
        if (a.Concat(b).Any(z => !double.IsFinite(z.Magnitude))) throw new ArgumentException("参与向量含非有限值。");
        var sa = a.Max(z => z.Magnitude); var sb = b.Max(z => z.Magnitude);
        if (sa == 0 || sb == 0) return 0;
        var dot = Complex.Zero; double aa = 0, bb = 0;
        for (var i = 0; i < a.Count; i++)
        { var x = a[i] / sa; var y = b[i] / sb; dot += Complex.Conjugate(x) * y; aa += x.Magnitude * x.Magnitude; bb += y.Magnitude * y.Magnitude; }
        return Math.Clamp(dot.Magnitude * dot.Magnitude / (aa * bb), 0, 1);
    }
}
