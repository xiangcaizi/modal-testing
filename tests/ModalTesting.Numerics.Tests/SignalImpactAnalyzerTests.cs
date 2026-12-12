using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Numerics.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class SignalImpactAnalyzerTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public async Task PreTriggerOffsetsAndDelayedResponsePreserveComplexH1AndOneSidedPower(int sign)
    {
        var reader = new SignalImpactFixture.Reader(); var options = SignalImpactFixture.Options(reader);
        const int delay = 7; const double gain = 2;
        // Independent time-domain impulses: the expected transfer is gain * exp(-j*w*delay).
        for (var i = 0; i < reader.Values[0].Length; i++) reader.Values[0][i] = .003;
        foreach (var trigger in new[] { 16384, 18000, 20000 })
            reader.Values[0][trigger + delay] += sign * gain * reader.Values[2][trigger] / .02 * .1 / SignalCalibration.StandardGravity;
        for (var i = 0; i < reader.Values[2].Length; i++) reader.Values[2][i] += .004;
        var analyzer = new SignalImpactAnalyzer();
        var review = Accept(await analyzer.DetectAsync(reader, options, [0], new(10, 64)));
        Assert.Equal(3, review.AcceptedCount);
        var result = Assert.Single(await analyzer.AnalyzeAsync(reader, options, review));
        foreach (var k in new[] { 0, 1, 100, 511, 512 })
        {
            var expected = sign * gain * System.Numerics.Complex.FromPolarCoordinates(1, -2 * Math.PI * k * delay / 1024);
            Assert.InRange((result.Bins[k].H1!.Value - expected).Magnitude, 0, 1e-12);
            var expectedForce = (40d * 40 + 25d * 25 + 40d * 40) / 3 / (1024d * 1024) * (k is 0 or 512 ? 1 : 2);
            Assert.Equal(expectedForce, result.Bins[k].Density.Force, 12);
            Assert.InRange(result.Bins[k].Coherence!.Value, .999999999, 1);
        }
    }
    private static SignalImpactReview Accept(SignalImpactReview review) => new(review.Settings, review.Responses,
        review.Candidates.Select(c => c.CanAccept ? c with { Decision = ImpactDecision.Accepted } : c).ToArray());
    [Fact] public async Task BlockBoundaryDetectionAndSignedSiEnsembleUseOnlyAcceptedImpacts()
    {
        var reader = new SignalImpactFixture.Reader(); var options = SignalImpactFixture.Options(reader); var analyzer = new SignalImpactAnalyzer();
        var detected = await analyzer.DetectAsync(reader, options, [0, 1], new(10, 64));
        Assert.Equal(new long[] { 16384, 18000, 20000 }, detected.Candidates.Select(c => c.TriggerSample)); Assert.Equal(0, detected.AcceptedCount);
        await Assert.ThrowsAsync<ArgumentException>(() => analyzer.AnalyzeAsync(reader, options, detected));
        var review = Accept(detected); var results = await analyzer.AnalyzeAsync(reader, options, review);
        Assert.Equal(2, results.Count); Assert.Equal(3, results[0].Source.AverageCount); Assert.Equal(SignalTransferSpectrum.ImpactAlgorithm, results[0].AlgorithmId);
        foreach (var k in new[] { 0, 1, 120, 512 })
        {
            Assert.InRange((results[0].Bins[k].H1!.Value - 2).Magnitude, 0, 1e-12);
            Assert.InRange((results[1].Bins[k].H1!.Value + .6).Magnitude, 0, 1e-12); Assert.InRange(results[0].Bins[k].Coherence!.Value, .999999999, 1);
        }
        Assert.True(reader.LargestRead <= 16384);
        var only = new SignalImpactReview(review.Settings, review.Responses, review.Candidates.Select((c, i) => i == 0 ? c : c with { Decision = ImpactDecision.Rejected, Reason = "exclude" }).ToArray());
        var single = await analyzer.AnalyzeAsync(reader, options, only); Assert.All(single[0].Bins, b => Assert.Null(b.Coherence));
        reader.Values[0][16384] += .01; await Assert.ThrowsAsync<InvalidDataException>(() => analyzer.AnalyzeAsync(reader, options, review));
    }
    [Fact] public async Task EnsembleAveragesSpectraRatherThanFrfRatios()
    {
        var reader = new SignalImpactFixture.Reader(); reader.Values[0][18000] *= 3;
        var options = SignalImpactFixture.Options(reader); var analyzer = new SignalImpactAnalyzer();
        var review = Accept(await analyzer.DetectAsync(reader, options, [0], new(10, 64)));
        var result = (await analyzer.AnalyzeAsync(reader, options, review))[0];
        var expected = (40d * 40 * 2 + 25d * 25 * 6 + 40d * 40 * 2) / (40d * 40 + 25d * 25 + 40d * 40);
        Assert.Equal(expected, result.Bins[100].H1!.Value.Real, 10); Assert.True(result.Bins[100].Coherence < 1);
    }
    [Fact] public async Task FlagsIncompleteDoubleOverloadTailAndPreTriggerAcrossAllResponses()
    {
        var reader = new SignalImpactFixture.Reader(8200, [20, 1200, 2400, 3600, 4800, 6000, 8100]);
        reader.Values[2][2500] = 1; reader.Values[1][3600] = 9.995;
        for (var i = 5640; i < 5760; i++) reader.Values[1][i] = .2;
        for (var i = 5936; i < 6000; i++) reader.Values[0][i] = i % 2 == 0 ? .2 : -.2;
        var options = SignalImpactFixture.Options(reader); var analyzer = new SignalImpactAnalyzer();
        var review = await analyzer.DetectAsync(reader, options, [0, 1], new(10, 64));
        Assert.Equal(7, review.Candidates.Count);
        Assert.Equal(SignalImpactFlags.Incomplete, review.Candidates[0].Flags); Assert.True(review.Candidates[1].CanAccept);
        Assert.True(review.Candidates[2].Flags.HasFlag(SignalImpactFlags.DoubleImpact)); Assert.Equal(1, review.Candidates[2].AdditionalTriggers);
        Assert.True(review.Candidates[3].Flags.HasFlag(SignalImpactFlags.Overload)); Assert.True(review.Candidates[4].Flags.HasFlag(SignalImpactFlags.Tail));
        Assert.True(review.Candidates[5].Flags.HasFlag(SignalImpactFlags.PreTrigger)); Assert.True(review.Candidates[6].Flags.HasFlag(SignalImpactFlags.Incomplete));
        Assert.Equal(1, Accept(review).AcceptedCount); review.Validate(options, 3);
        Assert.Throws<ArgumentException>(() => new SignalImpactReview(review.Settings, review.Responses, [review.Candidates[3] with { Decision = ImpactDecision.Accepted, Reason = "" }]));
    }
    [Fact] public async Task AnalyticalImpulseResponseRecoversKnownModeAndSignedResponse()
    {
        var reader = new SignalImpactFixture.Reader(modal: true); var options = SignalImpactFixture.Options(reader); var analyzer = new SignalImpactAnalyzer();
        var review = await analyzer.DetectAsync(reader, options, [0, 1], new(10, 64));
        Assert.All(review.Candidates, c => Assert.True(c.CanAccept, c.Quality + " " + c.WorstPreTriggerRatio));
        var results = await analyzer.AnalyzeAsync(reader, options, Accept(review));
        foreach (var result in results)
        {
            var input = new SignalTransferInput(result, 90, 150); var fit = new IsolatedModeFitter().Fit(input.Response, 90, 150);
            Assert.InRange(fit.FrequencyHz, 119.999, 120.001); Assert.InRange(fit.DampingRatio, .01999, .02001);
        }
        Assert.True((results[1].Bins[120].H1!.Value / results[0].Bins[120].H1!.Value + .6).Magnitude < 1e-12);
    }
    [Fact] public async Task NoTriggerLimitsInvalidParametersAndCancellationDoNotPublishPartialResults()
    {
        var reader = new SignalImpactFixture.Reader(2048, []); var options = SignalImpactFixture.Options(reader); var analyzer = new SignalImpactAnalyzer();
        Assert.Empty((await analyzer.DetectAsync(reader, options, [0], new(10, 64))).Candidates);
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => analyzer.DetectAsync(reader, options, [0], new(10, 64), cancel.Token));
        await Assert.ThrowsAsync<ArgumentException>(() => analyzer.DetectAsync(reader, options, [0], new(double.NaN, 64)));
        await Assert.ThrowsAsync<ArgumentException>(() => analyzer.DetectAsync(reader, options with { Window = SignalWindow.Hann }, [0], new(10, 64)));
        var many = new SignalImpactFixture.Reader(130000, Enumerable.Range(0, 101).Select(i => 100 + i * 1200).ToArray());
        await Assert.ThrowsAsync<ArgumentException>(() => analyzer.DetectAsync(many, SignalImpactFixture.Options(many), [0], new(10, 64)));
    }
}
