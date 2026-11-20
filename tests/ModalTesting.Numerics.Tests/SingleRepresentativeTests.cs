using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;
public sealed class SingleRepresentativeTests
{
    [Fact]
    public void RecoveredChainNeverSuggestsTwoOrdersOfSameMode()
    {
        var input = NoisySharedFixture.Create()[1].Data.Frf!; var orders = new List<ModalOrderResult>(); ModalPole? previous = null;
        for (var order = 2; order <= 20; order += 2)
        {
            var damping = order < 14 ? .02 : .04; var dz = previous is null ? (double?)null : Math.Abs(damping - previous.DampingRatio) / previous.DampingRatio;
            var stable = dz <= .1; var pole = new ModalPole(order, 0, 100, damping, previous is null ? PoleStability.New : stable ? PoleStability.FrequencyAndDamping : PoleStability.Frequency,
                stable ? previous!.Consecutive + 1 : 0, previous?.Index, previous is null ? null : 0, dz);
            orders.Add(new(order, order, order - 2, null, [pole])); previous = pole;
        }
        var scan = new AdvancedModalResult(input, new(20, 400, 2, 20), orders);
        Assert.Equal(new[] { "12:0" }, AdvancedModalIdentifier.Suggest(scan));
        Assert.Single(AdvancedModalIdentifier.Reconstruct(scan, AdvancedModalIdentifier.Suggest(scan)).Selected);
        Assert.Equal(new[] { "12:0" }, new SingleRepresentativeAssessment(scan).CentralKeys);
    }
    [Fact]
    public void CentralChoiceUsesEligiblePolesAndLocalErrorGuardWithoutChangingResults()
    {
        var m = NoisySharedFixture.Create(.003, 51)[1]; var scan = AdvancedModalIdentifier.AssessSingleCandidates(AdvancedModalIdentifier.Scan(m.Data.Frf!, new(20, 400, 4, 24)), m.Data.SignalTransfer, new());
        var before = System.Text.Json.JsonSerializer.Serialize(scan.CandidateReview!.Data);
        var assessment = new SingleRepresentativeAssessment(scan); var roots = SingleScanDiagnostics.ChainRoots(scan);
        Assert.Equal(AdvancedModalIdentifier.Suggest(scan), assessment.Choices.Take(16).Select(c => c.BaselineKey));
        foreach (var choice in assessment.Choices)
        {
            Assert.Equal(roots[choice.BaselineKey], roots[choice.CentralKey]);
            Assert.Equal(SharedCandidateStatus.Recommended, scan.CandidateReview.Evidence.Single(e => e.PoleKey == choice.CentralKey).Status);
            Assert.True(choice.CentralLocalError <= choice.BaselineLocalError);
            if (choice.EligibleCount < 3) Assert.Equal(choice.BaselineKey, choice.CentralKey);
        }
        Assert.Equal(before, System.Text.Json.JsonSerializer.Serialize(scan.CandidateReview.Data)); Assert.Empty(scan.Selected);
    }
    [Fact]
    public void OfflineAssignmentMaximizesMatchesBeforeDistanceAndCountsExtras()
    {
        EvaluationPole[] truth = [new(100, .02), new(101, .03)];
        EvaluationPole[] candidates = [new(100.2, .02), new(99.1, .02), new(250, .04)];
        var result = ModalSelectionEvaluation.Evaluate(truth, candidates);
        Assert.Equal(0, result.Missed); Assert.Equal(1, result.Extra); Assert.Equal(2, result.Matches.Select(m => m.EstimateIndex).Distinct().Count());
        Assert.Equal(1, result.Matches.Single(m => m.TruthIndex == 0).EstimateIndex);
        Assert.Equal(0, result.Matches.Single(m => m.TruthIndex == 1).EstimateIndex);
    }
    [Fact]
    public void CommonModesExcludeNewAndLostModesFromParameterChanges()
    {
        EvaluationPole[] truth = [new(80, .01), new(160, .02), new(240, .03)];
        var before = ModalSelectionEvaluation.Evaluate(truth, [new(80.1, .011), new(160, .02)]);
        var after = ModalSelectionEvaluation.Evaluate(truth, [new(80.01, .0101), new(240, .035)]);
        var change = ModalSelectionEvaluation.Compare(before, after);
        Assert.Equal(0, Assert.Single(change.Common).TruthIndex); Assert.Equal(new[] { 2 }, change.Gained); Assert.Equal(new[] { 1 }, change.Lost);
        Assert.True(Math.Abs(change.Common[0].DampingAfter) < Math.Abs(change.Common[0].DampingBefore));
        Assert.Equal(0, ModalSelectionEvaluation.Evaluate([], []).Extra);
    }
}
