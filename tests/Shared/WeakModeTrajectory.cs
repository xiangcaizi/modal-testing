using ModalTesting.Core.Models;

namespace ModalTesting.TestSupport;

public sealed record TrajectoryEdge(string Previous, string Current, double FrequencyChange, double DampingChange, bool Eligible, bool Assigned);
public sealed record WeakTrajectory(double TruthHz, string Diagnosis, int GeneratedOrders, int ActualLongestTransitions,
    int OracleLongestTransitions, int ProductionStableCandidates, IReadOnlyList<string> OraclePath, IReadOnlyList<ModalPole> NearbyPoles, IReadOnlyList<TrajectoryEdge> Edges);

/// <summary>Offline truth-guided diagnostic only. An admissible path is an upper bound, not a replacement matcher.</summary>
public static class WeakModeTrajectory
{
    public static WeakTrajectory Analyze(IReadOnlyList<ModalOrderResult> orders, ModalScanOptions options, double truthHz)
    {
        options.Validate();
        if (!double.IsFinite(truthHz) || truthHz <= 0) throw new ArgumentException("Invalid diagnostic truth frequency.");
        var nodes = new List<ModalPole>(); var edges = new List<TrajectoryEdge>();
        var prior = Array.Empty<ModalPole>(); var paths = new Dictionary<string, string[]>(); var actual = new Dictionary<string, int>();
        string[] best = []; var actualBest = 0; var generated = 0; var previousOrder = -1;
        foreach (var order in orders.OrderBy(o => o.Order))
        {
            if (order.Order != previousOrder + 2) { prior = []; paths.Clear(); actual.Clear(); }
            var current = order.Poles.Where(p => Math.Abs(p.FrequencyHz / truthHz - 1) <= .01).ToArray();
            if (current.Length > 0) generated++;
            nodes.AddRange(current); var nextPaths = new Dictionary<string, string[]>(); var nextActual = new Dictionary<string, int>();
            foreach (var p in current)
            {
                string[] path = [p.Key]; var depth = 0;
                foreach (var q in prior)
                {
                    var df = Math.Abs(p.FrequencyHz - q.FrequencyHz) / q.FrequencyHz;
                    var dz = Math.Abs(p.DampingRatio - q.DampingRatio) / q.DampingRatio;
                    var eligible = df <= options.FrequencyTolerance && dz <= options.DampingTolerance;
                    var assigned = p.PreviousIndex == q.Index;
                    edges.Add(new(q.Key, p.Key, df, dz, eligible, assigned));
                    if (!eligible) continue;
                    if (paths[q.Key].Length + 1 > path.Length) path = [.. paths[q.Key], p.Key];
                    if (assigned) depth = actual[q.Key] + 1;
                }
                nextPaths[p.Key] = path; nextActual[p.Key] = depth;
                if (path.Length > best.Length) best = path;
                actualBest = Math.Max(actualBest, depth);
            }
            paths = nextPaths; actual = nextActual; prior = current; previousOrder = order.Order;
        }
        var possible = Math.Max(0, best.Length - 1);
        var diagnosis = nodes.Count == 0 ? "no-nearby-candidate" : possible < options.StableTransitions ? "no-admissible-stable-path" :
            actualBest < options.StableTransitions ? "assignment-gap" : "stable-path-exists";
        return new(truthHz, diagnosis, generated, actualBest, possible, nodes.Count(p => p.Consecutive >= options.StableTransitions), best, nodes, edges);
    }
}
