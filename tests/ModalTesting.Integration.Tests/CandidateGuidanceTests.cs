using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Integration.Tests;

public sealed class CandidateGuidanceTests
{
    private static readonly ModalPole Pole = new(12, 0, 74, .01, PoleStability.FrequencyAndDamping, 3, 0, .001, .01);
    private static SingleCandidateEvidence Evidence(string key = "12:0") => new(key, SharedCandidateStatus.NeedsReview, 1,
        true, true, true, 70, 78, 17, new(Guid.Empty, "响应", true, .02, .02, 8, 1, true, "", 1e-8, 0, 64, ""), "");

    [Theory]
    [InlineData(false, CandidateNextStep.Chain)]
    [InlineData(true, CandidateNextStep.Noise)]
    public void LowNoiseSupportIsARejectionOnlyForTheAppliedNoisePolicy(bool noise, CandidateNextStep expected)
    {
        var current = Evidence(); current = current with { Response = current.Response! with { ModalToNoiseRatio = 3.43, NoiseSupported = false } };
        var advice = CandidateGuidance.Create(Pole, current, Evidence("10:0"), noise, 2);
        Assert.Equal(expected, advice.Step);
        if (noise) Assert.Contains("3.43", advice.Reason); else Assert.DoesNotContain("噪声", advice.Reason);
    }

    [Theory]
    [InlineData(false, CandidateNextStep.Evidence)]
    [InlineData(true, CandidateNextStep.Chain)]
    public void OverallErrorIsInformationalUnderNoisePolicy(bool noise, CandidateNextStep expected)
    {
        var current = Evidence(); current = current with { OverallQualityPassed = false, Response = current.Response! with { OrderRelativeError = .08 } };
        Assert.Equal(expected, CandidateGuidance.Create(Pole, current, Evidence("10:0"), noise, 2).Step);
    }

    [Theory]
    [InlineData(true, CandidateNextStep.Coverage)]
    [InlineData(false, CandidateNextStep.Resolution)]
    public void AFailingPredecessorRoutesToItsOwnEvidence(bool coverage, CandidateNextStep expected)
    {
        var previous = Evidence("10:0") with { BandCovered = !coverage, Resolved = coverage };
        var advice = CandidateGuidance.Create(Pole, Evidence(), previous, false, 2);
        Assert.Equal(expected, advice.Step); Assert.Equal("10:0", advice.TargetKey); Assert.StartsWith("上一阶", advice.Reason);
    }

    [Fact]
    public void MissingNoiseAndFailedEstimatesDoNotInventInputCorrections()
    {
        var e = Evidence(); var missing = e with { Response = e.Response! with { NoiseUnavailable = "缺少 H1 自谱及互谱", ModalToNoiseRatio = null, ResidualToNoiseRatio = null } };
        var advice = CandidateGuidance.Create(Pole, missing, Evidence("10:0"), true, 2);
        Assert.Equal(CandidateNextStep.Noise, advice.Step); Assert.Contains("缺少 H1", advice.Reason);
        var failed = e with { Response = null, Resolved = false, BandCovered = false };
        Assert.Equal(CandidateNextStep.Evidence, CandidateGuidance.Create(Pole, failed, null, false, 2).Step);
        Assert.Equal(CandidateNextStep.Review, CandidateGuidance.Create(Pole, null, null, false, 2).Step);
    }
}
