namespace ModalTesting.Core.Models;

public sealed record SingleRepresentativeChoice(string ChainKey, string BaselineKey, string CentralKey, int EligibleCount,
    double FrequencySpread, double DampingSpread, double? BaselineLocalError, double? CentralLocalError);

/// <summary>Alternative representatives from already eligible poles. No truth, new poles, or relaxed quality gates.</summary>
public sealed class SingleRepresentativeAssessment
{
    public const string Algorithm = "single-chain-medoid-local-guard-v1";
    public SingleRepresentativeAssessment(AdvancedModalResult scan)
    {
        var roots = SingleScanDiagnostics.ChainRoots(scan);
        var evidence = scan.CandidateReview?.Evidence.ToDictionary(e => e.PoleKey);
        Choices = scan.Poles.Where(p => evidence is null ? p.Consecutive >= scan.Options.StableTransitions : evidence[p.Key].Status == SharedCandidateStatus.Recommended)
            .GroupBy(p => roots[p.Key]).Select(group =>
            {
                var eligible = group.ToArray();
                var baseline = eligible.OrderByDescending(p => p.Consecutive).ThenByDescending(p => p.Order).First();
                double? Local(ModalPole p) => evidence?.GetValueOrDefault(p.Key)?.Response?.LocalRelativeError;
                var baselineError = Local(baseline);
                double Distance(ModalPole p) => eligible.Average(q => Math.Abs(Math.Log(p.FrequencyHz / q.FrequencyHz)) / scan.Options.FrequencyTolerance +
                    Math.Abs(Math.Log(p.DampingRatio / q.DampingRatio)) / scan.Options.DampingTolerance);
                // A real eligible pole closest to the chain's centre; never average poles into a new candidate.
                // Require three eligible orders and no worse local error in the saved per-order estimate.
                var central = eligible.Length < 3 || baselineError is null ? baseline : eligible.Where(p => Local(p) is { } error && error <= baselineError.Value)
                    .OrderBy(Distance).ThenBy(p => Local(p)).ThenByDescending(p => p.Consecutive).ThenByDescending(p => p.Order).First();
                return new SingleRepresentativeChoice(group.Key, baseline.Key, central.Key, eligible.Length,
                    eligible.Max(p => p.FrequencyHz) / eligible.Min(p => p.FrequencyHz) - 1,
                    eligible.Max(p => p.DampingRatio) / eligible.Min(p => p.DampingRatio) - 1, baselineError, Local(central));
            }).OrderBy(c => scan.Poles.Single(p => p.Key == c.BaselineKey).FrequencyHz).ToArray();
    }
    public IReadOnlyList<SingleRepresentativeChoice> Choices { get; }
    public IReadOnlyList<string> CentralKeys => Choices.Take(16).Select(c => c.CentralKey).ToArray();
}
