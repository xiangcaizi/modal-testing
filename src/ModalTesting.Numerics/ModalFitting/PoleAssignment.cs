namespace ModalTesting.Numerics.ModalFitting;

internal sealed record PoleMatchEdge(int Current, int Previous, bool Stable, double Cost);

/// <summary>Global one-to-one assignment: maximize fully stable pairs, then all eligible pairs, then minimize distance.</summary>
internal static class PoleAssignment
{
    internal static IReadOnlyList<PoleMatchEdge> Match(int currentCount, int previousCount, IEnumerable<PoleMatchEdge> candidates)
    {
        if (currentCount == 0 || previousCount == 0) return [];
        var edges = candidates.ToDictionary(e => (e.Current, e.Previous));
        var columns = previousCount + currentCount;
        double matchPenalty = currentCount + 1, stablePenalty = (currentCount + 1) * matchPenalty;
        double absent = (2 * currentCount + 2) * stablePenalty;
        double Cost(int row, int column)
        {
            if (column >= previousCount) return stablePenalty + matchPenalty;
            if (!edges.TryGetValue((row, column), out var edge)) return absent;
            var distance = Math.Clamp(edge.Cost, 0, 1e6);
            return (edge.Stable ? 0 : stablePenalty) + distance / (1 + distance);
        }
        // Rectangular Hungarian assignment, with one independent unmatched column per current pole.
        var u = new double[currentCount + 1]; var v = new double[columns + 1];
        var p = new int[columns + 1]; var way = new int[columns + 1];
        for (var i = 1; i <= currentCount; i++)
        {
            p[0] = i; var j0 = 0;
            var minimum = Enumerable.Repeat(double.PositiveInfinity, columns + 1).ToArray();
            var used = new bool[columns + 1];
            do
            {
                used[j0] = true; var i0 = p[j0]; var delta = double.PositiveInfinity; var j1 = 0;
                for (var j = 1; j <= columns; j++) if (!used[j])
                {
                    var value = Cost(i0 - 1, j - 1) - u[i0] - v[j];
                    if (value < minimum[j]) { minimum[j] = value; way[j] = j0; }
                    if (minimum[j] < delta) { delta = minimum[j]; j1 = j; }
                }
                for (var j = 0; j <= columns; j++)
                    if (used[j]) { u[p[j]] += delta; v[j] -= delta; } else minimum[j] -= delta;
                j0 = j1;
            } while (p[j0] != 0);
            do { var j1 = way[j0]; p[j0] = p[j1]; j0 = j1; } while (j0 != 0);
        }
        return Enumerable.Range(1, previousCount).Where(j => p[j] > 0 && edges.ContainsKey((p[j] - 1, j - 1)))
            .Select(j => edges[(p[j] - 1, j - 1)]).OrderBy(e => e.Current).ToArray();
    }
}
