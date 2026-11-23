using System.Numerics;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class GapCandidateExperimentTests
{
    private sealed record Track(int Start, int End, double F, double Z = .02);
    private static AdvancedModalResult Scan(Track[] tracks, FittedMode[]? modes = null, int? failedOrder = null)
    {
        modes ??= [new(100.05, .02, 1e-7)];
        var input = new FrequencyResponse(Enumerable.Range(0, 761).Select(i =>
        {
            var f = 20 + .5 * i;
            var h = modes.Aggregate(new Complex(1e-9, 0), (a,m) => a + m.ResponseAt(f));
            return new FrfSample(f, h);
        }), FrfUnit.MetresPerNewton, UnitOrigin.Derived, "artificial gap guard test");
        var orders = new List<ModalOrderResult>(); var previous = new Dictionary<int, ModalPole>();
        for (var order = 4; order <= 24; order += 2)
        {
            var current = new Dictionary<int, ModalPole>();
            if (order != failedOrder) foreach (var (t, id) in tracks.Select((t,i)=>(t,i)).Where(x => x.t.Start <= order && x.t.End >= order))
            {
                var prior = previous.GetValueOrDefault(id);
                current[id] = new(order, current.Count, t.F, t.Z, prior is null ? PoleStability.New : PoleStability.FrequencyAndDamping,
                    prior is null ? 0 : prior.Consecutive + 1, prior?.Index, prior is null ? null : 0, prior is null ? null : 0);
            }
            orders.Add(new(order, order, 0, order == failedOrder ? "injected failed order" : null, current.Values.ToArray())); previous = current;
        }
        return new(input, new(20,400), orders);
    }
    [Fact]
    public void IsolatedGapRemovesOneRepresentativeAndPreservesScanAndInputOrder()
    {
        var scan = Scan([new(8,12,100),new(16,24,100.05)]); var frozen = JsonSerializer.Serialize(scan);
        var result = GapCandidateExperiment.Evaluate(scan, ["12:0","24:0"]);
        Assert.Equal(new[] { "24:0" }, result.After); var decision=Assert.Single(result.Decisions);
        Assert.Equal("removed", decision.Status); Assert.Equal(14, decision.MissingOrder); Assert.Equal("12:0", decision.Removed);
        Assert.Equal(frozen, JsonSerializer.Serialize(scan));
        Assert.Equal(JsonSerializer.Serialize(result), JsonSerializer.Serialize(GapCandidateExperiment.Evaluate(scan,["24:0","12:0"])));
    }
    [Fact]
    public void SimultaneousClosePolesProtectDistinctTracksEvenOutsideGap()
    {
        var scan = Scan([new(4,6,100),new(4,6,100.05),new(8,12,100),new(16,24,100.05)]);
        var r=GapCandidateExperiment.Evaluate(scan,["12:0","24:0"]);
        Assert.Equal(r.Before,r.After);Assert.Equal("coexisting-poles",Assert.Single(r.Decisions).Status);
    }
    [Fact]
    public void AmbiguousPartnerGraphIsNeverResolvedByDeletionOrder()
    {
        var scan=Scan([new(8,12,100),new(16,18,100.05),new(22,24,100.1)]);
        var r=GapCandidateExperiment.Evaluate(scan,["12:0","18:0","24:0"]);
        Assert.Equal(r.Before,r.After);Assert.Equal(2,r.Decisions.Length);Assert.All(r.Decisions,d=>Assert.Equal("ambiguous-partner",d.Status));
    }
    [Fact]
    public void FailedAndLongerGapsNeverBecomeIdentityEvidence()
    {
        var failed=GapCandidateExperiment.Evaluate(Scan([new(8,12,100),new(16,24,100.05)],failedOrder:14),["12:0","24:0"]);
        Assert.Equal(failed.Before,failed.After);Assert.Equal("failed-order",Assert.Single(failed.Decisions).Status);
        var longer=GapCandidateExperiment.Evaluate(Scan([new(8,12,100),new(18,24,100.05)]),["12:0","24:0"]);
        Assert.Equal(longer.Before,longer.After);Assert.Empty(longer.Decisions);
    }
    [Fact]
    public void ResidualGuardPreservesTwoPhysicalModesWithDisjointObservedTracks()
    {
        var scan=Scan([new(8,12,100),new(16,24,100.5,.021)],[new(100,.02,1e-7),new(100.5,.021,-7e-8)]);
        var r=GapCandidateExperiment.Evaluate(scan,["12:0","24:0"]);
        Assert.Equal(r.Before,r.After);Assert.Equal("residual-guard",Assert.Single(r.Decisions).Status);
    }
    [Fact]
    public void DifferentDampingInvalidKeysAndCancellationAreProtected()
    {
        var scan=Scan([new(8,12,100),new(16,24,100.05,.04)]);
        Assert.Empty(GapCandidateExperiment.Evaluate(scan,["12:0","24:0"]).Decisions);
        Assert.Throws<ArgumentException>(()=>GapCandidateExperiment.Evaluate(scan,["missing"]));
        Assert.Throws<ArgumentException>(()=>GapCandidateExperiment.Evaluate(scan,["12:0","12:0"]));
        Assert.ThrowsAny<OperationCanceledException>(()=>GapCandidateExperiment.Evaluate(scan,[],new(true)));
    }
    [Fact]
    public void ProspectiveCasesContainTrueSubToleranceNeighborsAndDistinctControlLabels()
    {
        Assert.Equal(8,GapStudyCase.Validation.Count);Assert.Equal(2,GapStudyCase.Seeds.Length);
        Assert.Equal(4,GapStudyCase.Validation.Count(c=>c.Name.StartsWith("gap-close")||c.Name=="gap-three"));
        Assert.Equal("vf-noise",GapStudyCase.Validation.Single(c=>c.Name=="gap-noise").Input.Structure.Name);
        Assert.Equal(3,GapStudyCase.Validation.Sum(c=>c.Input.WeakIndices.Length));
    }
}
