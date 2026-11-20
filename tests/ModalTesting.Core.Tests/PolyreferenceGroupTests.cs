using System.Numerics;
using ModalTesting.Core.Models;

namespace ModalTesting.Core.Tests;

public sealed class PolyreferenceGroupTests
{
    private static readonly PolyreferenceScanOptions Options = new(2, 8);
    private static Complex[] Vector(params double[] values) => values.Select(v => new Complex(v, 0)).ToArray();
    private static readonly Complex[][] Plane = [Vector(1, 0, 0), Vector(0, 1, 0)];
    private static PolyreferenceOrderResult Order(int degree, Complex[][] vectors, double start = 100) => new(degree, degree * vectors[0].Length,
        vectors[0].Length, 0, null, vectors.Select((v, i) => new PolyreferencePole(degree, i, start, .01, v, 0, true)).ToArray());
    private static IReadOnlyList<PolyreferenceGroup> Assess(params PolyreferenceOrderResult[] orders) =>
        PolyreferenceGroupAssessment.Evaluate(orders, orders[0].Poles[0].Participation.Count, Options);

    [Fact]
    public void RotatedComplexBasisRemainsStableWithoutPairingIndividualVectors()
    {
        var rotated = new[] { new[] { new Complex(.6, 0), new Complex(0, .8), Complex.Zero },
            new[] { new Complex(0, .8), new Complex(.6, 0), Complex.Zero } };
        var groups = Assess(Order(2, Plane), Order(4, rotated), Order(6, Plane.Reverse().ToArray()), Order(8, rotated));
        Assert.Equal(4, groups.Count); Assert.Equal(2, groups[^1].ParticipationRank);
        Assert.InRange(groups[^1].SubspaceOverlap!.Value, .999999999999, 1);
        Assert.Equal(3, groups[^1].StableTransitions); Assert.True(groups[^1].Recommended);
    }
    [Fact]
    public void FullReferenceSpaceIsNotDiscriminatingEvenWithPerfectFrequencyStability()
    {
        Complex[][] plane = [Vector(1, 0), Vector(0, 1)];
        var g = Assess(Order(2, plane), Order(4, plane), Order(6, plane), Order(8, plane))[^1];
        Assert.Equal(3, g.ParameterTransitions); Assert.Null(g.SubspaceOverlap); Assert.False(g.Recommended);
        Assert.Contains("无区分力", g.Reason); Assert.Equal(0, g.StableTransitions);
    }
    [Fact]
    public void CollinearComponentsDoNotCountAsTwoIndependentModes()
    {
        Complex[][] collinear = [Vector(1, 0, 0), Vector(-1, 0, 0)];
        var g = Assess(Order(2, collinear), Order(4, collinear), Order(6, collinear))[^1];
        Assert.Equal(1, g.ParticipationRank); Assert.False(g.Recommended); Assert.Contains("秩不足", g.Reason);
    }
    [Fact]
    public void DifferentSubspaceCannotPassUsingFrequencyAndDampingAlone()
    {
        var g = Assess(Order(2, Plane), Order(4, Plane), Order(6, [Vector(1, 0, 0), Vector(0, 0, 1)]))[^1];
        Assert.Equal(.5, g.SubspaceOverlap!.Value, 12); Assert.Equal(0, g.StableTransitions);
        Assert.Contains("重叠未通过", g.Reason);
    }
    [Fact]
    public void FailureOrDisappearingGroupBreaksContinuity()
    {
        var failed = new PolyreferenceOrderResult(6, 18, 0, null, "分解失败", []);
        var g = Assess(Order(2, Plane), Order(4, Plane), failed, Order(8, Plane))[^1];
        Assert.Null(g.PreviousKey); Assert.Equal(0, g.ParameterTransitions); Assert.Equal(0, g.StableTransitions);
        var split = Order(6, Plane) with { Poles = Order(6, Plane).Poles.Select(p => p with { RepeatedCluster = false }).ToArray() };
        Assert.Equal(0, Assess(Order(2, Plane), Order(4, Plane), split, Order(8, Plane))[^1].StableTransitions);
    }
    [Fact]
    public void ChangedMemberCountAndAmbiguousNeighboursDoNotManufactureAChain()
    {
        var g = Assess(Order(2, [.. Plane, Vector(0, 0, 1)]), Order(4, Plane))[^1];
        Assert.False(g.Recommended); Assert.Contains("成员数改变", g.Reason);
        var first = Order(2, Plane); var second = Order(2, Plane, 100.1);
        var combined = first with { Poles = first.Poles.Concat(second.Poles.Select(p => p with { Index = p.Index + 2 })).ToArray() };
        g = Assess(combined, Order(4, Plane))[^1];
        Assert.Null(g.PreviousKey); Assert.Contains("不唯一", g.Reason);
    }
    [Fact]
    public void TransitiveNeighbourChainCannotTurnBroadClusterIntoRepeatedModes()
    {
        Complex[][] vectors = [Vector(1, 0, 0, 0), Vector(0, 1, 0, 0), Vector(0, 0, 1, 0)];
        PolyreferenceOrderResult Wide(int degree) => Order(degree, vectors) with
        { Poles = Order(degree, vectors).Poles.Select((p, i) => p with { FrequencyHz = p.FrequencyHz + i * .0008 }).ToArray() };
        var g = Assess(Wide(2), Wide(4), Wide(6))[^1];
        Assert.False(g.Recommended); Assert.Contains("跨度过大", g.Reason);
    }
    [Fact]
    public void DampingChangesAndFrequencyDriftBreakEvidence()
    {
        var changed = Order(6, Plane) with { Poles = Order(6, Plane).Poles.Select(p => p with { DampingRatio = .02 }).ToArray() };
        var g = Assess(Order(2, Plane), Order(4, Plane), changed)[^1];
        Assert.Equal(0, g.StableTransitions); Assert.Equal(1, g.DampingChange);
        g = Assess(Order(2, Plane), Order(4, Plane), Order(6, Plane, 103))[^1];
        Assert.Null(g.PreviousKey); Assert.Equal(0, g.StableTransitions);
    }
}
