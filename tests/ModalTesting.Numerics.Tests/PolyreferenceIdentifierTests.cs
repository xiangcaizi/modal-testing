using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class PolyreferenceIdentifierTests
{
    private static readonly PolyreferenceScanOptions Options = new(2, 12);

    [Theory]
    [InlineData(180, false)] [InlineData(102, false)] [InlineData(180, true)] [InlineData(102, true)]
    public void MatrixPolesAndParticipationAgreeWithIndependentOscillators(double second, bool discrete)
    {
        var scan = PolyreferenceModalIdentifier.Scan(PolyreferenceFixture.Create(secondHz: second, discrete: discrete), Options);
        var order = scan.Orders.Single(o => o.Degree == (discrete ? 2 : 8));
        Assert.Null(order.Failure);
        foreach (var (frequency, mode) in new[] { (100d, 0), (second, 1) })
        {
            var pole = order.Poles.MinBy(p => Math.Abs(p.FrequencyHz - frequency))!;
            Assert.InRange(Math.Abs(pole.FrequencyHz / frequency - 1), 0, discrete ? 1e-9 : 1e-5);
            Assert.InRange(Math.Abs(pole.DampingRatio / .012 - 1), 0, discrete ? 1e-8 : 1e-3);
            Assert.InRange(PolyreferenceModalIdentifier.ParticipationMac(pole.Participation, PolyreferenceFixture.Participation[mode].Select(v => new Complex(v, 0)).ToArray()), .999, 1);
            Assert.InRange(pole.EigenpairResidual, 0, 1e-10);
        }
        if (!discrete)
        {
            var chosen = new[] { 100d, second }.Select(f => order.Poles.MinBy(p => Math.Abs(p.FrequencyHz - f))!.Key).ToArray();
            var fit = PolyreferenceReconstructor.Reconstruct(scan, chosen);
            Assert.All(fit.RelativeErrors, error => Assert.InRange(error!.Value, 0, .001));
        }
    }

    [Fact]
    public void ExactRepeatedPolesRemainTwoIndependentComponentsButAreNotIndividuallyRecommended()
    {
        var scan = PolyreferenceModalIdentifier.Scan(PolyreferenceFixture.Create(secondHz: 100, discrete: true), Options);
        var poles = scan.Orders[0].Poles;
        Assert.Equal(2, poles.Count);
        Assert.All(poles, p => { Assert.InRange(Math.Abs(p.FrequencyHz - 100), 0, 1e-7); Assert.True(p.RepeatedCluster); Assert.Equal(0, p.StableTransitions); });
        Assert.InRange(PolyreferenceModalIdentifier.ParticipationMac(poles[0].Participation, poles[1].Participation), 0, .999);
    }

    [Theory]
    [InlineData(0)] [InlineData(1)]
    public void MissingReferenceInformationFailsExplicitly(double gain)
    {
        var error = Assert.Throws<ArgumentException>(() => PolyreferenceModalIdentifier.Scan(PolyreferenceFixture.Create(gain: gain, collinear: true), Options));
        Assert.Contains(gain == 0 ? "全零" : "参考信息不足", error.Message);
    }

    [Fact]
    public void ComplexParticipationIsIdentifiedWithConjugateResidueReconstruction()
    {
        var scan = PolyreferenceModalIdentifier.Scan(PolyreferenceFixture.Create(complexModes: true), Options);
        var poles = scan.Orders.Single(o => o.Degree == 8).Poles;
        var chosen = new[] { 100d, 180d }.Select(f => poles.MinBy(p => Math.Abs(p.FrequencyHz - f))!).ToArray();
        for (var i = 0; i < chosen.Length; i++)
            Assert.InRange(PolyreferenceModalIdentifier.ParticipationMac(chosen[i].Participation, PolyreferenceFixture.ComplexParticipation(i)), .99999, 1);
        var fit = PolyreferenceReconstructor.Reconstruct(scan, chosen.Select(p => p.Key));
        Assert.All(fit.RelativeErrors, e => Assert.InRange(e!.Value, 0, .001));
    }

    [Theory]
    [InlineData(.001, 1)] [InlineData(0, .01)] [InlineData(.001, .1)]
    public void NoiseAndWeakModeHaveBoundedErrorsAndOneToOneStableChains(double noise, double weak)
    {
        var scan = PolyreferenceModalIdentifier.Scan(PolyreferenceFixture.Create(noise: noise, weak: weak), Options);
        foreach (var frequency in new[] { 100d, 180d })
        {
            var good = scan.Poles.Where(p => p.StableTransitions >= 2 && Math.Abs(p.FrequencyHz / frequency - 1) < .001).ToArray();
            Assert.NotEmpty(good);
            Assert.All(good, p => Assert.InRange(Math.Abs(p.DampingRatio / .012 - 1), 0, .03));
        }
        Assert.All(scan.Orders, o => Assert.Equal(o.Poles.Count(p => p.PreviousIndex is not null), o.Poles.Where(p => p.PreviousIndex is not null).Select(p => p.PreviousIndex).Distinct().Count()));
    }

    [Fact]
    public void CommonGainSignsAndChannelScalePreserveFrequenciesWithExpectedParticipationChange()
    {
        var original = PolyreferenceModalIdentifier.Scan(PolyreferenceFixture.Create(), Options);
        foreach (var (gain, outputs, references) in new[]
        {
            (1e80, new[] { 1d, 1, 1 }, new[] { 1d, 1 }),
            (1e-80, new[] { -2d, .25, 3 }, new[] { -3d, .2 })
        })
        {
            var scan = PolyreferenceModalIdentifier.Scan(PolyreferenceFixture.Create(gain: gain, outputGains: outputs, referenceGains: references), Options);
            var order = scan.Orders.Single(o => o.Degree == 8);
            for (var i = 0; i < 2; i++)
            {
                var frequency = i == 0 ? 100 : 180; var p = order.Poles.MinBy(p => Math.Abs(p.FrequencyHz - frequency))!;
                Assert.InRange(Math.Abs(p.FrequencyHz / frequency - 1), 0, 1e-5);
                Assert.InRange(PolyreferenceModalIdentifier.ParticipationMac(p.Participation,
                    PolyreferenceFixture.Participation[i].Select((v, j) => new Complex(v * references[j], 0)).ToArray()), .99999, 1);
            }
        }
        var reversed = PolyreferenceModalIdentifier.Scan(new(original.Input.Measurements.Reverse(), 20, 300, true), Options);
        Assert.Equal(original.Orders.SelectMany(o => o.Poles).Select(p => p.FrequencyHz), reversed.Poles.Select(p => p.FrequencyHz));
    }

    [Fact]
    public void ExactRepeatedContinuousModesReconstructTogetherButSingleComponentCannotExplainMatrix()
    {
        var scan = PolyreferenceModalIdentifier.Scan(PolyreferenceFixture.Create(secondHz: 100), Options);
        var poles = scan.Orders.Single(o => o.Degree == 8).Poles.Where(p => Math.Abs(p.FrequencyHz - 100) < .001).ToArray();
        Assert.Equal(2, poles.Length); Assert.All(poles, p => Assert.True(p.RepeatedCluster));
        var together = PolyreferenceReconstructor.Reconstruct(scan, poles.Select(p => p.Key));
        Assert.All(together.RelativeErrors, e => Assert.InRange(e!.Value, 0, .001));
        var single = PolyreferenceReconstructor.Reconstruct(scan, [poles[0].Key]);
        Assert.True(single.RelativeErrors.Max() > .1);
        // Compare reconstructed matrices, not individual vectors of a non-unique repeated-mode basis.
    }

    [Fact]
    public void ThreeReferencesAndFourModesUseBlockCompanionAndJointReconstruction()
    {
        var scan = PolyreferenceModalIdentifier.Scan(PolyreferenceFixture.ThreeReferences(), Options);
        var order = scan.Orders.Single(o => o.Degree == 8); Assert.Equal(24, order.CompanionDimension);
        var truth = new[] { (65d, .008), (110d, .02), (113d, .025), (240d, .015) };
        var chosen = truth.Select(t => order.Poles.MinBy(p => Math.Abs(p.FrequencyHz - t.Item1))!).ToArray();
        Assert.Equal(4, chosen.Select(p => p.Key).Distinct().Count());
        for (var i = 0; i < truth.Length; i++)
        {
            Assert.InRange(Math.Abs(chosen[i].FrequencyHz / truth[i].Item1 - 1), 0, .0001);
            Assert.InRange(Math.Abs(chosen[i].DampingRatio / truth[i].Item2 - 1), 0, .01);
        }
        var fit = PolyreferenceReconstructor.Reconstruct(scan, chosen.Select(p => p.Key));
        Assert.All(fit.RelativeErrors, e => Assert.InRange(e!.Value, 0, .005));
    }

    [Fact]
    public void ActualReferencePermutationPermutesParticipationAndRetainsPoles()
    {
        var input = PolyreferenceFixture.Create();
        var items = input.Measurements.Select(m => new Measurement(new(m.Definition.Id, m.Definition.Name, m.Definition.Response,
            m.Definition.Excitation with { Code = m.Definition.Excitation.Code == "F1" ? "F2" : "F1" }), m.Data));
        var scan = PolyreferenceModalIdentifier.Scan(new(items, 20, 300, true), Options);
        var order = scan.Orders.Single(o => o.Degree == 8);
        for (var i = 0; i < 2; i++)
        {
            var frequency = i == 0 ? 100 : 180; var p = order.Poles.MinBy(p => Math.Abs(p.FrequencyHz - frequency))!;
            Assert.InRange(Math.Abs(p.FrequencyHz / frequency - 1), 0, 1e-5);
            Assert.InRange(PolyreferenceModalIdentifier.ParticipationMac(p.Participation,
                PolyreferenceFixture.Participation[i].Reverse().Select(v => new Complex(v, 0)).ToArray()), .99999, 1);
        }
    }

    [Fact]
    public void SingleReferenceRemainsValidAndHighDegreeFailureDoesNotReusePreviousPoles()
    {
        var input = PolyreferenceFixture.Create();
        var single = new FrfMatrixInput(input.Measurements.Where(m => m.Definition.Excitation.Code == "F1"), 20, 300, true);
        var scan = PolyreferenceModalIdentifier.Scan(single, Options);
        foreach (var f in new[] { 100d, 180d }) Assert.Contains(scan.Poles, p => p.StableTransitions >= 2 && Math.Abs(p.FrequencyHz - f) < .01);
        var full = PolyreferenceFixture.Create(count: 16001);
        var narrow = PolyreferenceModalIdentifier.Scan(new(full.Measurements, 98, 102, true), new(2, 24));
        Assert.Contains(narrow.Orders, o => o.Failure is not null);
        Assert.All(narrow.Orders.Where(o => o.Failure is not null), o => Assert.Empty(o.Poles));
        for (var i = 1; i < narrow.Orders.Count; i++) if (narrow.Orders[i - 1].Failure is not null)
            Assert.All(narrow.Orders[i].Poles, p => { Assert.Null(p.PreviousIndex); Assert.Equal(0, p.StableTransitions); });
    }

    [Fact]
    public void ReconstructorRejectsDuplicateChainUnknownKeysAndCancellation()
    {
        var scan = PolyreferenceModalIdentifier.Scan(PolyreferenceFixture.Create(), Options);
        var p = scan.Poles.First(p => p.StableTransitions >= 1);
        Assert.Throws<ArgumentException>(() => PolyreferenceReconstructor.Reconstruct(scan, [p.Key, $"{p.Degree - 2}:{p.PreviousIndex}"]));
        Assert.Throws<ArgumentException>(() => PolyreferenceReconstructor.Reconstruct(scan, [p.Key, p.Key]));
        Assert.Throws<ArgumentException>(() => PolyreferenceReconstructor.Reconstruct(scan, ["unknown"]));
        Assert.Throws<OperationCanceledException>(() => PolyreferenceReconstructor.Reconstruct(scan, [p.Key], new(true)));
    }

    [Fact]
    public void ParticipationMacIsHermitianAndScaleSafe()
    {
        Complex[] a = [new(1, 0), Complex.ImaginaryOne]; Complex[] b = [new(1, 0), -Complex.ImaginaryOne];
        Assert.Equal(0, PolyreferenceModalIdentifier.ParticipationMac(a, b));
        Assert.InRange(PolyreferenceModalIdentifier.ParticipationMac(a, a.Select(z => z * new Complex(1e200, -1e200)).ToArray()), .99999999999999, 1);
        Assert.Equal(0, PolyreferenceModalIdentifier.ParticipationMac(a, [Complex.Zero, Complex.Zero]));
        Assert.Throws<ArgumentException>(() => PolyreferenceModalIdentifier.ParticipationMac(a, [new(double.NaN, 0), Complex.One]));
    }

    [Fact]
    public void CancellationAndScaleLimitsAreEnforced()
    {
        var input = PolyreferenceFixture.Create(); using var source = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => PolyreferenceModalIdentifier.Scan(input, Options, source.Token, new Cancel(source)));
        Assert.Throws<ArgumentException>(() => PolyreferenceModalIdentifier.Scan(input, new(3, 12)));
        Assert.Throws<ArgumentException>(() => PolyreferenceModalIdentifier.Scan(PolyreferenceFixture.Create(count: 50), Options));
    }
    private sealed class Cancel(CancellationTokenSource source) : IProgress<int> { public void Report(int value) => source.Cancel(); }

    [Fact]
    public void RepeatedGroupWithThreeReferencesHasIndependentStableSubspace()
    {
        var scan = PolyreferenceModalIdentifier.Scan(PolyreferenceFixture.ThreeReferences(middleSpacing: 0), new(2, 12));
        var groups = scan.Groups.Where(g => Math.Abs(g.FrequencyHz - 110) < .01).ToArray();
        Assert.Contains(groups, g => g.Recommended && g.ParticipationRank == 2 && g.SubspaceOverlap > .999);
        var selected = scan.Orders.Single(o => o.Degree == 8).Poles.OrderBy(p => Math.Abs(p.FrequencyHz - 110)).Take(2).ToList();
        foreach (var hz in new[] { 65d, 240d }) selected.Add(scan.Orders.Single(o => o.Degree == 8).Poles.MinBy(p => Math.Abs(p.FrequencyHz - hz))!);
        var fit = PolyreferenceReconstructor.Reconstruct(scan, selected.Select(p => p.Key));
        Assert.All(fit.RelativeErrors, e => Assert.InRange(e!.Value, 0, .005));
        var g = groups.Last(g => g.PreviousKey is not null); var previous = scan.Groups.Single(p => p.Key == g.PreviousKey);
        Assert.Throws<ArgumentException>(() => PolyreferenceReconstructor.Reconstruct(scan, [g.Members[0], previous.Members[1]]));
    }

    [Theory]
    [InlineData(0, 0, 1, 7)]
    [InlineData(.0001, 0, 1, 7)]
    [InlineData(.1, .0001, 1, 7)]
    [InlineData(3, .001, .1, 7)]
    [InlineData(3, .001, .1, 51)]
    [InlineData(3, .001, .1, 913)]
    public void RepeatedNearAndNoisyWeakModesHaveDistinctPolesAndBoundedReconstruction(double spacing, double noise, double weak, int seed)
    {
        var scan = PolyreferenceModalIdentifier.Scan(PolyreferenceFixture.ThreeReferences(spacing, noise, weak, seed), new(2, 12));
        var order = scan.Orders.Single(o => o.Degree == 8); Assert.Null(order.Failure);
        var selected = new List<PolyreferencePole>();
        foreach (var hz in new[] { 65d, 110d, 110 + spacing, 240d })
        {
            var p = order.Poles.Where(p => !selected.Any(s => s.Key == p.Key)).MinBy(p => Math.Abs(p.FrequencyHz - hz))!;
            Assert.InRange(Math.Abs(p.FrequencyHz / hz - 1), 0, .002); selected.Add(p);
        }
        double[] damping = [.008, .02, spacing < .01 ? .02 : .025, .015];
        for (var i = 0; i < selected.Count; i++) Assert.InRange(Math.Abs(selected[i].DampingRatio / damping[i] - 1), 0, .10);
        var fit = PolyreferenceReconstructor.Reconstruct(scan, selected.Select(p => p.Key));
        Assert.All(fit.RelativeErrors, e => Assert.InRange(e!.Value, 0, .02));
        if (spacing >= .1) Assert.DoesNotContain(scan.Groups, g => g.MinimumHz < 110.01 && g.MaximumHz > 110 + spacing - .01);
    }
}
