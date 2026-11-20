using System.Numerics;

namespace ModalTesting.Core.Models;

/// <summary>Derived evidence, not a physical mode count. Member vectors need not have a unique basis.</summary>
public sealed record PolyreferenceGroup(int Degree, int Index, IReadOnlyList<string> Members,
    double MinimumHz, double MaximumHz, double DampingRatio, int ParticipationRank,
    string? PreviousKey, double? FrequencyChange, double? DampingChange, double? SubspaceOverlap,
    int ParameterTransitions, int StableTransitions, bool Recommended, string Reason)
{
    public string Key => $"{Degree}:G{Index}";
    public double FrequencyHz => (MinimumHz + MaximumHz) / 2;
}

/// <summary>
/// Evaluates saved poles only: no identification or reconstruction is repeated on opening a project.
/// The overlap is mean squared cosine of principal angles (projector overlap), NOT minimum MAC.
/// Full reference-space spans have no discriminatory power and never yield a recommendation.
/// </summary>
public static class PolyreferenceGroupAssessment
{
    public const string Algorithm = "repeated-group-projector-v1";
    public const double ClusterTolerance = 1e-5;
    public const double RankTolerance = 1e-8;

    private sealed record Group(PolyreferencePole[] Poles, Complex[][] Basis, bool Compact)
    {
        public double Minimum => Poles.Min(p => p.FrequencyHz);
        public double Maximum => Poles.Max(p => p.FrequencyHz);
        public double Damping => Poles.Average(p => p.DampingRatio);
    }

    public static IReadOnlyList<PolyreferenceGroup> Evaluate(IReadOnlyList<PolyreferenceOrderResult> orders,
        int references, PolyreferenceScanOptions options)
    {
        var result = new List<PolyreferenceGroup>();
        (Group Data, PolyreferenceGroup Evidence)[] previous = [];
        foreach (var order in orders)
        {
            var groups = Cluster(order.Poles);
            var next = new List<(Group, PolyreferenceGroup)>();
            for (var i = 0; i < groups.Length; i++)
            {
                var g = groups[i];
                var matches = previous.Where(p => FrequencyChange(g, p.Data) <= options.FrequencyTolerance).ToArray();
                var before = matches.Length == 1 ? matches[0] : default;
                // Ambiguous merging/splitting must not manufacture a stable history.
                var unique = matches.Length == 1 && groups.Count(v => FrequencyChange(v, before.Data) <= options.FrequencyTolerance) == 1;
                double? df = unique ? FrequencyChange(g, before.Data) : null;
                double? dz = unique ? Math.Abs(g.Damping - before.Data.Damping) / before.Data.Damping : null;
                var sameSize = unique && g.Poles.Length == before.Data.Poles.Length;
                var independent = g.Basis.Length == g.Poles.Length && g.Compact;
                var parametersPass = sameSize && independent && before.Data.Compact &&
                    before.Data.Basis.Length == before.Data.Poles.Length && dz <= options.DampingTolerance;
                var informative = independent && g.Basis.Length < references;
                double? overlap = sameSize && informative && before.Data.Basis.Length == g.Basis.Length
                    ? Overlap(g.Basis, before.Data.Basis) : null;
                var parameterCount = parametersPass ? before.Evidence.ParameterTransitions + 1 : 0;
                var stable = parametersPass && overlap >= options.ParticipationMacMinimum;
                var count = stable ? before.Evidence.StableTransitions + 1 : 0;
                var recommended = count >= options.StableTransitions;
                var reason = !g.Compact ? "邻接成组但整体跨度过大，需复核分组" :
                    !independent ? "组内参与分量秩不足，不能确认独立分量数" :
                    !unique ? (matches.Length == 0 ? "无相邻次数组；新组或稳定链中断" : "跨次数匹配不唯一，稳定链中断") :
                    !sameSize ? "组成员数改变，稳定链中断" :
                    !parametersPass ? "组频率、阻尼或独立性未联合通过" :
                    !informative ? "占满参考空间，子空间相似度无区分力；需联合重构复核" :
                    !stable ? "子空间重叠未通过门槛" :
                    !recommended ? "组证据通过，连续次数尚不足" : "组稳定候选；仍需联合重构与测量质量复核";
                var evidence = new PolyreferenceGroup(order.Degree, i,
                    Array.AsReadOnly(g.Poles.Select(p => p.Key).ToArray()), g.Minimum, g.Maximum, g.Damping, g.Basis.Length,
                    unique ? before.Evidence.Key : null, df, dz, overlap, parameterCount, count, recommended, reason);
                result.Add(evidence); next.Add((g, evidence));
            }
            previous = next.ToArray();
        }
        return result.AsReadOnly();
    }

    private static double FrequencyChange(Group current, Group previous) =>
        Math.Max(Math.Abs(current.Minimum - previous.Minimum) / previous.Minimum,
            Math.Abs(current.Maximum - previous.Maximum) / previous.Maximum);

    private static Group[] Cluster(IReadOnlyList<PolyreferencePole> poles)
    {
        var remaining = poles.Where(p => p.RepeatedCluster).OrderBy(p => p.FrequencyHz).ThenBy(p => p.Index).ToList();
        var groups = new List<Group>();
        while (remaining.Count > 0)
        {
            var members = new List<PolyreferencePole> { remaining[0] }; remaining.RemoveAt(0);
            for (var j = 0; j < members.Count; j++)
                foreach (var p in remaining.Where(p => Distance(p, members[j]) < ClusterTolerance).ToArray())
                { members.Add(p); remaining.Remove(p); }
            if (members.Count < 2) continue;
            var values = members.OrderBy(p => p.FrequencyHz).ThenBy(p => p.Index).ToArray();
            var compact = values.All(a => values.All(b => Distance(a, b) < ClusterTolerance));
            groups.Add(new(values, Basis(values.Select(p => p.Participation).ToArray()), compact));
        }
        return groups.ToArray();
    }
    private static double Distance(PolyreferencePole a, PolyreferencePole b) =>
        Complex.Abs(a.Pole - b.Pole) / Math.Min(a.Pole.Magnitude, b.Pole.Magnitude);

    // Pivoted modified Gram-Schmidt with reorthogonalization; vectors are normalized by scan validation.
    private static Complex[][] Basis(IReadOnlyList<Complex>[] vectors)
    {
        var remaining = vectors.Select(v => v.ToArray()).ToList(); var basis = new List<Complex[]>();
        while (remaining.Count > 0)
        {
            foreach (var vector in remaining)
                for (var pass = 0; pass < 2; pass++) foreach (var q in basis)
                {
                    var dot = Dot(q, vector);
                    for (var j = 0; j < vector.Length; j++) vector[j] -= q[j] * dot;
                }
            var pivot = remaining.MaxBy(v => Dot(v, v).Real)!;
            var norm = Math.Sqrt(Math.Max(0, Dot(pivot, pivot).Real));
            if (norm <= RankTolerance) break;
            basis.Add(pivot.Select(z => z / norm).ToArray()); remaining.Remove(pivot);
        }
        return basis.ToArray();
    }
    private static Complex Dot(IReadOnlyList<Complex> a, IReadOnlyList<Complex> b)
    { var value = Complex.Zero; for (var i = 0; i < a.Count; i++) value += Complex.Conjugate(a[i]) * b[i]; return value; }
    private static double Overlap(Complex[][] a, Complex[][] b) =>
        Math.Clamp(a.Sum(x => b.Sum(y => Math.Pow(Dot(x, y).Magnitude, 2))) / a.Length, 0, 1);
}
