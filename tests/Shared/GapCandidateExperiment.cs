using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;

namespace ModalTesting.TestSupport;

public sealed record GapDecision(string Earlier, string Later, int MissingOrder, double FrequencyDifference, double DampingDifference,
    string Status, string? Removed, double? GlobalBefore, double? GlobalAfter, double? LocalBefore, double? LocalAfter, string? Failure,
    ModalResidue[] ProposedResidues, double? ProposedUpper, double? ProposedLower);
public sealed record GapSelection(string[] Before, string[] After, GapDecision[] Decisions);

/// <summary>Research-only subset selection. A proposed identity across one missing order is not physical proof.</summary>
public static class GapCandidateExperiment
{
    public const string Algorithm = "research-single-gap-subset-v1";
    public const double ErrorRatioLimit = 1.01;
    private sealed record Edge(ModalPole Earlier, ModalPole Later, int MissingOrder, double Df, double Dz);

    public static GapSelection Evaluate(AdvancedModalResult scan, IReadOnlyList<string> keys, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var poles = scan.Poles.ToDictionary(p => p.Key);
        if (keys.Distinct().Count() != keys.Count || keys.Any(k => !poles.ContainsKey(k))) throw new ArgumentException("Invalid baseline selection.");
        var before = keys.OrderBy(k => poles[k].FrequencyHz).ThenBy(k => k, StringComparer.Ordinal).ToArray();
        if (before.Length < 2) return new(before, before.ToArray(), []);
        var baseline = AdvancedModalIdentifier.Reconstruct(scan, before, token);
        var roots = SingleScanDiagnostics.ChainRoots(scan);
        var chains = scan.Poles.GroupBy(p => roots[p.Key]).ToDictionary(g => g.Key, g => g.ToArray());
        var edges = new List<Edge>();
        bool Near(ModalPole a, ModalPole b) => Math.Abs(a.FrequencyHz - b.FrequencyHz) / Math.Min(a.FrequencyHz, b.FrequencyHz) <= scan.Options.FrequencyTolerance
            && Math.Abs(a.DampingRatio - b.DampingRatio) / Math.Min(a.DampingRatio, b.DampingRatio) <= scan.Options.DampingTolerance;
        for (var i = 0; i < before.Length; i++) for (var j = i + 1; j < before.Length; j++)
        {
            var a = poles[before[i]]; var b = poles[before[j]];
            if (!Near(a, b)) continue;
            var ca = chains[roots[a.Key]]; var cb = chains[roots[b.Key]];
            if (ca[0].Order > cb[0].Order) { (a, b) = (b, a); (ca, cb) = (cb, ca); }
            if (cb[0].Order - ca[^1].Order != 4) continue;
            edges.Add(new(a, b, ca[^1].Order + 2, Math.Abs(a.FrequencyHz - b.FrequencyHz) / Math.Min(a.FrequencyHz, b.FrequencyHz),
                Math.Abs(a.DampingRatio - b.DampingRatio) / Math.Min(a.DampingRatio, b.DampingRatio)));
        }
        var current = before.ToHashSet(); var decisions = new List<GapDecision>();
        foreach (var e in edges.OrderBy(e => e.MissingOrder).ThenBy(e => e.Earlier.FrequencyHz).ThenBy(e => e.Earlier.Key, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            void Add(string status, string? removed = null, double? ga = null, double? lb = null, double? la = null, string? failure = null, AdvancedModalResult? trial = null) =>
                decisions.Add(new(e.Earlier.Key, e.Later.Key, e.MissingOrder, e.Df, e.Dz, status, removed, baseline.RelativeError, ga, lb, la, failure,
                    trial?.Selected.ToArray() ?? [], trial?.UpperResidual, trial?.LowerResidual));
            if (scan.Orders.Single(o => o.Order == e.MissingOrder).Failure is not null) { Add("failed-order"); continue; }
            // Simultaneous poles are evidence against silently identifying the two tracks.
            if (scan.Orders.Any(o => o.Poles.Any(a => Near(a, e.Earlier) && o.Poles.Any(b => b.Key != a.Key && Near(b, e.Later)))))
            { Add("coexisting-poles"); continue; }
            if (new[] { e.Earlier.Key, e.Later.Key }.Any(k => edges.Count(x => x.Earlier.Key == k || x.Later.Key == k) != 1))
            { Add("ambiguous-partner"); continue; }
            var pair = new[] { e.Earlier, e.Later }.OrderByDescending(p => p.Consecutive).ThenByDescending(p => p.Order).ThenBy(p => p.FrequencyHz).ToArray();
            var removed = pair[1].Key; var proposed = current.Where(k => k != removed).OrderBy(k => poles[k].FrequencyHz).ToArray();
            try
            {
                var result = AdvancedModalIdentifier.Reconstruct(scan, proposed, token);
                var spacing = scan.Band.Zip(scan.Band.Skip(1), (a,b) => b.FrequencyHz - a.FrequencyHz).Max();
                var width = Math.Max(3 * spacing, 5 * Math.Max(e.Earlier.FrequencyHz * e.Earlier.DampingRatio, e.Later.FrequencyHz * e.Later.DampingRatio));
                var local = scan.Band.Where(s => s.FrequencyHz >= Math.Min(e.Earlier.FrequencyHz, e.Later.FrequencyHz) - width &&
                    s.FrequencyHz <= Math.Max(e.Earlier.FrequencyHz, e.Later.FrequencyHz) + width).ToArray();
                var lb = Error(local, baseline); var la = Error(local, result);
                if (result.RelativeError!.Value <= ErrorRatioLimit * baseline.RelativeError!.Value + 1e-12 && la <= ErrorRatioLimit * lb + 1e-12)
                { current.Remove(removed); Add("removed", removed, result.RelativeError, lb, la, trial: result); }
                else Add("residual-guard", null, result.RelativeError, lb, la, trial: result);
            }
            catch (Exception ex) when (ex is ArgumentException or ArithmeticException or MathNet.Numerics.NonConvergenceException)
            { Add("numerical-failure", failure: ex.Message); }
        }
        token.ThrowIfCancellationRequested();
        return new(before, current.OrderBy(k => poles[k].FrequencyHz).ThenBy(k => k, StringComparer.Ordinal).ToArray(), decisions.ToArray());
    }

    public static double Error(IReadOnlyList<FrfSample> band, AdvancedModalResult model)
    {
        var scale = band.Max(s => s.Magnitude);
        if (!(scale > 0)) throw new ArgumentException("Empty local signal energy.");
        double residual = 0, energy = 0;
        foreach (var s in band) { residual += Math.Pow(((model.ResponseAt(s.FrequencyHz) - s.Value) / scale).Magnitude, 2); energy += Math.Pow(s.Magnitude / scale, 2); }
        var error = Math.Sqrt(residual / energy);
        return double.IsFinite(error) ? error : throw new ArithmeticException("Nonfinite gap selection error.");
    }
}
