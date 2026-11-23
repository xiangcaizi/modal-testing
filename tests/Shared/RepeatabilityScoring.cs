namespace ModalTesting.TestSupport;

public sealed record RepeatabilityScore(SelectionEvaluation Selection, int[] AmbiguousTruthIndices);

/// <summary>Offline scoring only. Preserve coverage counts but flag every competing admissible identity.</summary>
public static class RepeatabilityScoring
{
    public static RepeatabilityScore Evaluate(IReadOnlyList<EvaluationPole> truth, IReadOnlyList<EvaluationPole> estimates)
    {
        var evaluation = ModalSelectionEvaluation.Evaluate(truth, estimates);
        var edges = truth.Select(t => estimates.Select((e, j) => (e, j)).Where(pair => Math.Abs(pair.e.FrequencyHz / t.FrequencyHz - 1) <= .01).Select(pair => pair.j).ToArray()).ToArray();
        var ambiguous = Enumerable.Range(0, truth.Count).Where(i => edges[i].Length > 1 ||
            edges[i].Any(j => edges.Count(list => list.Contains(j)) > 1)).ToArray();
        return new(evaluation, ambiguous);
    }
}
