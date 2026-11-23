namespace ModalTesting.Core.Models;

public sealed record SinglePolicyComparison(ModalPole Pole, SingleCandidateEvidence Strict, SingleCandidateEvidence Noise,
    SingleCandidateEvidence? PreviousStrict, SingleCandidateEvidence? PreviousNoise);

/// <summary>Read-only policy comparison from saved per-order estimates. Never scans, fits or changes selection.</summary>
public sealed class SingleCandidatePolicyAudit
{
    private SingleCandidatePolicyAudit(IReadOnlyList<SinglePolicyComparison> rows) => Rows = rows;
    public IReadOnlyList<SinglePolicyComparison> Rows { get; }
    public static SingleCandidatePolicyAudit Create(AdvancedModalResult scan, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var saved = scan.CandidateReview ?? throw new ArgumentException("本扫描尚无逐阶质量依据，请先重新评估候选。");
        var strict = saved.Data.Options.NoiseAssumptionsConfirmed ?
            new SingleCandidateReview(scan, saved.Transfer, saved.Data with { Options = new() }) : saved;
        token.ThrowIfCancellationRequested();
        var noise = saved.Data.Options.NoiseAssumptionsConfirmed ? saved :
            new SingleCandidateReview(scan, saved.Transfer, saved.Data with { Options = new(NoiseAssumptionsConfirmed: true) });
        token.ThrowIfCancellationRequested();
        var a = strict.Evidence.ToDictionary(e => e.PoleKey); var b = noise.Evidence.ToDictionary(e => e.PoleKey);
        return new(Array.AsReadOnly(scan.Poles.Select(p =>
        {
            var previous = p.PreviousIndex is { } i ? $"{p.Order - 2}:{i}" : "";
            return new SinglePolicyComparison(p, a[p.Key], b[p.Key], a.GetValueOrDefault(previous), b.GetValueOrDefault(previous));
        }).ToArray()));
    }
}
