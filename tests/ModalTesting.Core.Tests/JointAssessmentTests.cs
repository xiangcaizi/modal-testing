using ModalTesting.Core.Models;
using ModalTesting.TestSupport;

namespace ModalTesting.Core.Tests;

public sealed class JointAssessmentTests
{
    [Fact]
    public void FailedTrialCannotClaimStabilityAndSnapshotsAreImmutable()
    {
        var fit = AnalyticSpectrum.MultiProject(false).MultiMode!.Fit;
        var good = AnalyticSpectrum.Assessment(fit); Assert.True(good.IsStable);
        Assert.All(good.Metrics, m => { Assert.Equal(0, m.FrequencyChangePercent); Assert.InRange(m.CommonBandErrorPercent!.Value, 0, 1e-10); });
        var trials = good.Trials.ToArray(); var stable = new JointFitAssessment(fit, true, trials); trials[0] = new(trials[0].Kind, null, "失败");
        Assert.True(stable.IsStable);
        var failed = AnalyticSpectrum.Assessment(fit, true); Assert.False(failed.IsStable); Assert.Null(failed.Metrics[2].DampingChangePercent);
        Assert.Equal("频段不足", failed.Metrics[2].Detail);
        Assert.Equal(1, failed.IncompleteCount);
        Assert.Equal("未完成", failed.Metrics[2].Outcome);
        Assert.All(good.Metrics, m => Assert.Equal("通过", m.Outcome));
    }
    [Fact]
    public void SensitiveParametersAndSignChangesAreNotMarkedStable()
    {
        var fit = AnalyticSpectrum.MultiProject(false).MultiMode!.Fit; var good = AnalyticSpectrum.Assessment(fit);
        foreach (var multiplier in new[] { 1.2, -1d })
        {
            var trials = good.Trials.ToArray(); var original = trials[0].Fit!;
            var modes = original.Modes.Select(m => m with { StaticCompliance = m.StaticCompliance * multiplier });
            trials[0] = trials[0] with { Fit = new(original.Input, original.MinimumFrequencyHz, original.MaximumFrequencyHz, original.InitialFrequencies, modes, original.Background) };
            var result = new JointFitAssessment(fit, false, trials);
            Assert.False(result.IsStable); Assert.False(result.Metrics[0].Passed); Assert.True(result.Metrics[0].ComplianceChangePercent > 10);
            Assert.Equal("需复核", result.Metrics[0].Outcome);
            Assert.Equal(0, result.IncompleteCount);
        }
    }
    [Theory] [InlineData(true)] [InlineData(false)]
    public void FrequencyOrDampingDriftFailsChecks(bool frequency)
    {
        var fit = AnalyticSpectrum.MultiProject(false).MultiMode!.Fit; var trials = AnalyticSpectrum.Assessment(fit).Trials.ToArray();
        var original = trials[0].Fit!;
        var modes = original.Modes.Select(m => frequency ? m with { FrequencyHz = m.FrequencyHz * 1.01 } : m with { DampingRatio = m.DampingRatio * 1.2 });
        trials[0] = trials[0] with { Fit = new(original.Input, original.MinimumFrequencyHz, original.MaximumFrequencyHz, original.InitialFrequencies, modes, original.Background) };
        Assert.False(new JointFitAssessment(fit, false, trials).Metrics[0].Passed);
    }
    [Theory] [InlineData("order")] [InlineData("count")] [InlineData("band")] [InlineData("failure")] [InlineData("source")]
    public void InconsistentAssessmentIsRejected(string defect)
    {
        var fit = AnalyticSpectrum.MultiProject(false).MultiMode!.Fit; var trials = AnalyticSpectrum.Assessment(fit).Trials.ToArray();
        if (defect == "order") Array.Reverse(trials);
        if (defect == "count") trials = trials.Take(3).ToArray();
        if (defect == "band") trials[0] = trials[0] with { Fit = fit };
        if (defect == "failure") trials[0] = trials[0] with { Failure = "同时成功和失败" };
        if (defect == "source") trials = AnalyticSpectrum.Assessment(AnalyticSpectrum.MultiProject(false).MultiMode!.Fit).Trials.ToArray();
        Assert.Throws<ArgumentException>(() => new JointFitAssessment(fit, false, trials));
    }
}
