namespace ModalTesting.TestSupport;

public sealed record EvaluationPole(double FrequencyHz, double DampingRatio);
public sealed record MatchedMode(int TruthIndex, int EstimateIndex, double FrequencyRelativeError, double DampingRelativeError);
public sealed record SelectionEvaluation(int Missed, int Extra, IReadOnlyList<MatchedMode> Matches);
public sealed record PairedModeChange(int TruthIndex, double FrequencyBefore, double FrequencyAfter, double DampingBefore, double DampingAfter);
public sealed record SelectionChange(IReadOnlyList<PairedModeChange> Common, IReadOnlyList<int> Gained, IReadOnlyList<int> Lost);

/// <summary>Offline truth assignment only. Maximize one-to-one matches, then minimize frequency distance.</summary>
public static class ModalSelectionEvaluation
{
    public static SelectionEvaluation Evaluate(IReadOnlyList<EvaluationPole> truth, IReadOnlyList<EvaluationPole> estimates, double tolerance = .01)
    {
        if (truth.Count > 12 || tolerance <= 0 || !double.IsFinite(tolerance) || truth.Concat(estimates).Any(p =>
            !double.IsFinite(p.FrequencyHz) || p.FrequencyHz <= 0 || !double.IsFinite(p.DampingRatio) || p.DampingRatio <= 0)) throw new ArgumentException("Invalid offline evaluation inputs.");
        var states = new Dictionary<int, (double Cost, List<MatchedMode> Pairs)> { [0] = (0, []) };
        for (var j = 0; j < estimates.Count; j++)
        {
            var next = new Dictionary<int, (double Cost, List<MatchedMode> Pairs)>(states);
            foreach (var (mask, state) in states)
                for (var i = 0; i < truth.Count; i++)
                {
                    var df = estimates[j].FrequencyHz / truth[i].FrequencyHz - 1;
                    if ((mask & (1 << i)) != 0 || Math.Abs(df) > tolerance) continue;
                    var target = mask | (1 << i); var cost = state.Cost + Math.Abs(df);
                    if (next.TryGetValue(target, out var old) && cost >= old.Cost) continue;
                    next[target] = (cost, [..state.Pairs, new(i, j, df, estimates[j].DampingRatio / truth[i].DampingRatio - 1)]);
                }
            states = next;
        }
        var best = states.Values.OrderByDescending(s => s.Pairs.Count).ThenBy(s => s.Cost).First();
        return new(truth.Count - best.Pairs.Count, estimates.Count - best.Pairs.Count, best.Pairs.OrderBy(p => p.TruthIndex).ToArray());
    }
    public static SelectionChange Compare(SelectionEvaluation before, SelectionEvaluation after)
    {
        var a = before.Matches.ToDictionary(m => m.TruthIndex); var b = after.Matches.ToDictionary(m => m.TruthIndex);
        return new(a.Keys.Intersect(b.Keys).Order().Select(i => new PairedModeChange(i, a[i].FrequencyRelativeError, b[i].FrequencyRelativeError,
            a[i].DampingRelativeError, b[i].DampingRelativeError)).ToArray(), b.Keys.Except(a.Keys).Order().ToArray(), a.Keys.Except(b.Keys).Order().ToArray());
    }
}
