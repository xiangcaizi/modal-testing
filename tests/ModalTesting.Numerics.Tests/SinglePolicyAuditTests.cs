using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;
public sealed class SinglePolicyAuditTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadOnlyAuditReproducesBothActualPoliciesAndPredecessors(bool currentNoise)
    {
        var input = WeightedScanCase.Development[0].Covariance(.003, 17);
        var raw = AdvancedModalIdentifier.Scan(input.Response, new(20, 400, 4, 12));
        var scan = AdvancedModalIdentifier.AssessSingleCandidates(raw, input, new(NoiseAssumptionsConfirmed: currentNoise));
        var saved = scan.CandidateReview; var poles = scan.Poles.ToArray();
        var audit = SingleCandidatePolicyAudit.Create(scan);
        foreach (var useNoise in new[] { false, true })
        {
            var expected = AdvancedModalIdentifier.AssessSingleCandidates(scan, input, new(NoiseAssumptionsConfirmed: useNoise));
            Assert.Equal(expected.CandidateReview!.Evidence, audit.Rows.Select(r => useNoise ? r.Noise : r.Strict));
        }
        foreach (var r in audit.Rows)
        {
            if (r.Pole.PreviousIndex is { } i)
                Assert.Equal($"{r.Pole.Order - 2}:{i}", r.PreviousNoise!.PoleKey);
            else Assert.Null(r.PreviousNoise);
        }
        Assert.Same(saved, scan.CandidateReview); Assert.Equal(poles, scan.Poles); Assert.Equal(currentNoise, scan.CandidateReview!.Data.Options.NoiseAssumptionsConfirmed);
    }
    [Fact]
    public void LegacyScanAndCancellationCannotInventAnAudit()
    {
        var raw = AdvancedModalIdentifier.Scan(AdvancedModalIdentifierTests.Fixture([100, 200]), new(10, 500, 4, 10));
        Assert.Throws<ArgumentException>(() => SingleCandidatePolicyAudit.Create(raw));
        Assert.Throws<OperationCanceledException>(() => SingleCandidatePolicyAudit.Create(raw, new CancellationToken(true)));
    }
    [Fact]
    public void MissingH1RemainsUnavailableAndCommittedReconstructionIsPreserved()
    {
        var raw = AdvancedModalIdentifier.Scan(AdvancedModalIdentifierTests.Fixture([100, 200]), new(10, 500, 4, 16));
        var reviewed = AdvancedModalIdentifier.AssessSingleCandidates(raw, null, new());
        var fit = AdvancedModalIdentifier.Reconstruct(reviewed, AdvancedModalIdentifier.Suggest(reviewed));
        var residues = fit.Selected; var samples = fit.Samples;
        var audit = SingleCandidatePolicyAudit.Create(fit);
        Assert.Same(residues, fit.Selected); Assert.Same(samples, fit.Samples);
        Assert.All(audit.Rows.Where(r => r.Noise.Response is not null), r =>
        {
            Assert.Contains("缺少 H1", r.Noise.Response!.NoiseUnavailable);
            Assert.Null(r.Noise.Response.ModalToNoiseRatio); Assert.NotEqual(SharedCandidateStatus.Recommended, r.Noise.Status);
        });
    }
}
