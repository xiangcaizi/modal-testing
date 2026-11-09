using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;
namespace ModalTesting.Numerics.Tests;
public sealed class SignalTransferAnalyzerTests
{
    [Theory] [InlineData(0)] [InlineData(50)] [InlineData(75)]
    public async Task WelchDensitiesAgreeWithIndependentDirectDftForNoisyNonPeriodicSelection(int overlap)
    {
        var reader = new SignalTransferFixture.Reader(2, 0); var random = new Random(934);
        for (var i = 0; i < reader.Values[2].Length; i++)
        { reader.Values[2][i] = (random.NextDouble() - .5) * .01; reader.Values[0][i] = (i > 0 ? reader.Values[2][i - 1] : 0) * 2 + (random.NextDouble() - .5) * .002; }
        var options = SignalTransferFixture.Options(reader.Header, 1003) with { StartSample = 13, SegmentLength = 256, Window = SignalWindow.Hann, OverlapPercent = overlap };
        var result = (await new SignalTransferAnalyzer().AnalyzeAsync(reader, options, [0]))[0];
        const int n = 256; var window = Enumerable.Range(0, n).Select(i => .5 - .5 * Math.Cos(2 * Math.PI * i / n)).ToArray();
        foreach (var k in new[] { 0, 1, 17, 68, 128 })
        {
            double ff = 0, yy = 0; var fy = System.Numerics.Complex.Zero; var count = 0;
            for (long start = 13; start + n <= 1016; start += n * (100 - overlap) / 100)
            {
                System.Numerics.Complex Dft(int channel, double scale)
                {
                    var values = reader.Values[channel].Skip((int)start).Take(n).Select(v => v * scale).ToArray(); var mean = values.Average();
                    return Enumerable.Range(0, n).Select(i => (values[i] - mean) * window[i] * System.Numerics.Complex.FromPolarCoordinates(1, -2 * Math.PI * k * i / n)).Aggregate((a, b) => a + b);
                }
                var f = Dft(2, 50); var y = Dft(0, SignalCalibration.StandardGravity * 10);
                ff += f.Magnitude * f.Magnitude; yy += y.Magnitude * y.Magnitude; fy += System.Numerics.Complex.Conjugate(f) * y; count++;
            }
            var factor = (k == 0 || k == 128 ? 1d : 2d) / (reader.Header.ActualRateHz * window.Sum(w => w * w) * count);
            Assert.Equal(ff * factor, result.Bins[k].Density.Force, 12); Assert.Equal(yy * factor, result.Bins[k].Density.Response, 12);
            Assert.True((fy * factor - result.Bins[k].Density.Cross).Magnitude < 1e-12);
            Assert.InRange(result.Bins[k].Coherence!.Value, 0, 1);
        }
    }
    [Fact] public async Task TimeDomainToTwoSignedComplexFrfsToModalFitPreservesSiAndReferenceOrder()
    {
        var reader = new SignalTransferFixture.Reader(); var options = SignalTransferFixture.Options(reader.Header);
        var results = await new SignalTransferAnalyzer().AnalyzeAsync(reader, options, [0, 1]);
        var alone = (await new SignalTransferAnalyzer().AnalyzeAsync(reader, options, [0]))[0];
        Assert.Equal(results[0].Fingerprint, alone.Fingerprint); // Another response must not change this pair's source identity.
        using var bytes = new MemoryStream(); using (var writer = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true))
            for (var i = 0; i < reader.SampleCount; i++) { writer.Write(reader.Values[2][i]); writer.Write(reader.Values[0][i]); }
        Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes.ToArray())), alone.Source.SampleFingerprint);
        Assert.Equal(2, results.Count); Assert.Equal(3, results[0].Source.AverageCount); Assert.Equal(17, results[0].Source.UnusedTailSamples);
        Assert.True(reader.LargestRead <= 16384);
        for (var c = 0; c < 2; c++)
        {
            foreach (var b in results[c].Bins.Where(b => b.FrequencyHz is >= 70 and <= 170))
            { Assert.True((b.H1!.Value - SignalTransferFixture.Accelerance(b.FrequencyHz, c == 0 ? 1 : -.6)).Magnitude < 1e-8); Assert.InRange(b.Coherence!.Value, .99999999, 1); }
            Assert.Null(results[c].Bins[20].H1);
            var input = new SignalTransferInput(results[c], 90, 150); var fit = new IsolatedModeFitter().Fit(input.Response, 90, 150);
            Assert.InRange(fit.FrequencyHz, 119.999, 120.001); Assert.InRange(fit.DampingRatio, .01999, .02001);
        }
    }
    [Fact] public async Task SingleSegmentHidesCoherenceAndCancellationPropagates()
    {
        var reader = new SignalTransferFixture.Reader(1, 0); var options = SignalTransferFixture.Options(reader.Header, reader.SampleCount);
        var result = (await new SignalTransferAnalyzer().AnalyzeAsync(reader, options, [0]))[0];
        Assert.All(result.Bins, b => Assert.Null(b.Coherence));
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SignalTransferAnalyzer().AnalyzeAsync(reader, options, [0], cancel.Token));
    }
    [Fact] public async Task InvalidPairsAndOverloadCannotBecomeFitInput()
    {
        var reader = new SignalTransferFixture.Reader(); var options = SignalTransferFixture.Options(reader.Header);
        await Assert.ThrowsAsync<ArgumentException>(() => new SignalTransferAnalyzer().AnalyzeAsync(reader, options, [2]));
        await Assert.ThrowsAsync<ArgumentException>(() => new SignalTransferAnalyzer().AnalyzeAsync(reader, options, [0, 0]));
        await Assert.ThrowsAsync<ArgumentException>(() => new SignalTransferAnalyzer().AnalyzeAsync(reader, options with { Channel = 0 }, [1]));
        reader.Values[0][10] = 10;
        var result = (await new SignalTransferAnalyzer().AnalyzeAsync(reader, options, [0]))[0];
        Assert.Equal(1, result.Source.ResponseOverloads); Assert.Throws<ArgumentException>(() => new SignalTransferInput(result, 90, 150));
    }
    [Fact] public async Task HannOverlapUsesCommonSegmentsAndKeepsTransferPhase()
    {
        var reader = new SignalTransferFixture.Reader(4, 5);
        for (var i = 0; i < reader.Values[0].Length; i++) reader.Values[0][i] = -3 * reader.Values[2][i];
        var options = SignalTransferFixture.Options(reader.Header, reader.SampleCount) with { Window = SignalWindow.Hann, OverlapPercent = 50 };
        var result = (await new SignalTransferAnalyzer().AnalyzeAsync(reader, options, [0]))[0];
        var expected = -3 * SignalCalibration.StandardGravity / .1 * .02;
        Assert.Equal(7, result.Source.AverageCount); Assert.Equal(5, result.Source.UnusedTailSamples);
        foreach (var b in result.Bins.Where(b => b.H1 is not null)) { Assert.Equal(expected, b.H1!.Value.Real, 9); Assert.Equal(0, b.H1.Value.Imaginary, 9); }
    }
}
