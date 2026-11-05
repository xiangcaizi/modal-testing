using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Numerics.Spectra;

namespace ModalTesting.Numerics.Tests;

public sealed class ImpactSpectrumAnalyzerTests
{
    private static ImpactRecord Record(double[] force, double[] response, double forceSensitivity = .01, double responseSensitivity = .02)
    {
        var settings = new AcquisitionSettings(2048, force.Length, 16, 20,
            new("F", "F1", "+Z", SignalQuantity.Force, forceSensitivity, 10),
            new("A", "R1", "+Z", SignalQuantity.Acceleration, responseSensitivity, 10));
        return new(Guid.NewGuid(), DateTimeOffset.UtcNow, CaptureOrigin.Simulation, "analytical fixture", settings, 0,
            force.Zip(response, (f, a) => new VoltageSample(f * forceSensitivity, a * responseSensitivity)));
    }
    private static SpectralAnalysis Analyze(SpectralOptions options, params ImpactRecord[] records) => new ImpactSpectrumAnalyzer().Analyze(
        new(records[0].Settings, records.Select(r => new ImpactEntry(r, ImpactDecision.Accepted, ""))), options);
    private static double[] Impulse(int n, int position, double amplitude)
    { var values = new double[n]; values[position] = amplitude; return values; }
    private static void Near(double expected, double actual, double tolerance = 2e-9) =>
        Assert.True(Math.Abs(expected - actual) <= tolerance * Math.Max(1, Math.Abs(expected)), $"Expected {expected:G17}, actual {actual:G17}");

    [Theory]
    [InlineData(256, SpectralWindow.Rectangular, false)]
    [InlineData(257, SpectralWindow.Rectangular, true)]
    [InlineData(300, SpectralWindow.Rectangular, false)]
    [InlineData(256, SpectralWindow.PeriodicHann, true)]
    [InlineData(257, SpectralWindow.PeriodicHann, false)]
    [InlineData(300, SpectralWindow.PeriodicHann, true)]
    public void EverySpectrumBinMatchesIndependentDirectDftAndParseval(int n, SpectralWindow windowKind, bool removeMean)
    {
        var force = Enumerable.Range(0, n).Select(i => 2d + (i == 16 ? 50 : i == 17 ? 25 : 0)).ToArray();
        var response = Enumerable.Range(0, n).Select(i => -3d + (i >= 18 ? 4 * Math.Exp(-(i - 18) / 40d) * Math.Cos((i - 18) * .4) : 0)).ToArray();
        var result = Analyze(new(windowKind, removeMean), Record(force, response));
        var window = Enumerable.Range(0, n).Select(i => windowKind == SpectralWindow.Rectangular ? 1 : .5 - .5 * Math.Cos(2 * Math.PI * i / n)).ToArray();
        var f = force.Select((v, i) => (v - (removeMean ? 2 : 0)) * window[i]).ToArray();
        var a = response.Select((v, i) => (v - (removeMean ? -3 : 0)) * window[i]).ToArray();
        Complex Dft(double[] signal, int k)
        {
            Complex sum = 0;
            for (var j = 0; j < n; j++) sum += signal[j] * new Complex(Math.Cos(2 * Math.PI * j * k / n), -Math.Sin(2 * Math.PI * j * k / n));
            return sum;
        }
        for (var k = 0; k <= n / 2; k++)
        {
            var fd = Dft(f, k); var ad = Dft(a, k);
            var factor = (k == 0 || (n % 2 == 0 && k == n / 2) ? 1d : 2d) / (2048 * window.Sum(w => w * w));
            var expectedCross = Complex.Conjugate(fd) * ad * factor; var bin = result.Bins[k];
            Near(k * 2048d / n, bin.FrequencyHz); Near(fd.Magnitude * fd.Magnitude * factor, bin.Density.Force);
            Near(ad.Magnitude * ad.Magnitude * factor, bin.Density.Response);
            Near(expectedCross.Real, bin.Density.Cross.Real); Near(expectedCross.Imaginary, bin.Density.Cross.Imaginary);
            Assert.Null(bin.Coherence);
        }
        Near(f.Sum(v => v * v) / window.Sum(w => w * w), result.Bins.Sum(b => b.Density.Force) * result.ResolutionHz);
        Near(a.Sum(v => v * v) / window.Sum(w => w * w), result.Bins.Sum(b => b.Density.Response) * result.ResolutionHz);
    }

    [Fact]
    public void H1UsesAverageSpectraRatherThanAverageTransferFunctionsAndHasCorrectPhase()
    {
        var result = Analyze(new(), Record(Impulse(256, 16, 40), Impulse(256, 19, 80)),
            Record(Impulse(256, 16, 80), Impulse(256, 19, 320)));
        for (var k = 0; k < result.Bins.Count; k++)
        {
            var expected = Complex.FromPolarCoordinates(3.6, -2 * Math.PI * k * 3 / 256);
            Near(expected.Real, result.Bins[k].H1!.Value.Real); Near(expected.Imaginary, result.Bins[k].H1!.Value.Imaginary);
            Near(14400d * 14400 / (4000 * 54400d), result.Bins[k].Coherence!.Value);
        }
    }

    [Fact]
    public void IndependentOutputDisturbanceReducesCoherenceWhileCrossSpectrumCancelsIt()
    {
        var a = Impulse(256, 19, 80); a[23] = 40;
        var b = Impulse(256, 19, 80); b[23] = -40;
        var result = Analyze(new(), Record(Impulse(256, 16, 40), a), Record(Impulse(256, 16, 40), b));
        Assert.All(result.Bins, bin => { Near(2, bin.Magnitude!.Value); Near(.8, bin.Coherence!.Value); });
    }

    [Fact]
    public void CalibrationIsPerRecordAndPendingRejectedRecordsDoNotContribute()
    {
        var first = Record(Impulse(256, 16, 40), Impulse(256, 19, 80));
        var second = Record(Impulse(256, 16, 40), Impulse(256, 19, 80), .02, .03);
        var ignored = Record(Impulse(256, 16, 80), Impulse(256, 19, 300));
        var session = new AcquisitionSession(first.Settings, new[] { new ImpactEntry(first, ImpactDecision.Accepted, ""),
            new ImpactEntry(second, ImpactDecision.Accepted, ""), new ImpactEntry(ignored, ImpactDecision.Rejected, "noise") });
        var result = new ImpactSpectrumAnalyzer().Analyze(session, new());
        Assert.Equal(2, result.AverageCount); Assert.All(result.Bins, bin => { Near(2, bin.Magnitude!.Value); Near(1, bin.Coherence!.Value); });
    }

    [Fact]
    public void UnexcitedBinsAndAbsentResponseNeverFabricateCoherenceOrInfiniteFrf()
    {
        var force = Impulse(256, 16, 40); force[17] = 40;
        var result = Analyze(new(), Record(force, new double[256]), Record(force, new double[256]));
        Assert.Null(result.Bins[^1].H1); Assert.Null(result.Bins[^1].Coherence);
        Assert.Equal(Complex.Zero, result.Bins[0].H1); Assert.Null(result.Bins[0].PhaseDegrees);
        Assert.All(result.Bins, b => Assert.Null(b.Coherence));
    }

    [Fact]
    public void CancellationIsObserved()
    {
        var record = Record(Impulse(32767, 16, 40), Impulse(32767, 19, 80));
        var session = new AcquisitionSession(record.Settings, new[] { new ImpactEntry(record, ImpactDecision.Accepted, "") });
        Assert.Throws<OperationCanceledException>(() => new ImpactSpectrumAnalyzer().Analyze(session, new(), new CancellationToken(true)));
    }

    [Theory]
    [InlineData(32768)] [InlineData(32767)]
    public void LargestSupportedTransformsRetainDelayAndFrequencyGrid(int n)
    {
        var result = Analyze(new(), Record(Impulse(n, 16, 40), Impulse(n, 19, 80)));
        Assert.Equal(n / 2 + 1, result.Bins.Count);
        foreach (var k in new[] { 0, 1, 127, n / 2 })
        {
            Near(k * 2048d / n, result.Bins[k].FrequencyHz);
            var h = Complex.FromPolarCoordinates(2, -2 * Math.PI * k * 3 / n);
            Near(h.Real, result.Bins[k].Real!.Value); Near(h.Imaginary, result.Bins[k].Imaginary!.Value);
        }
    }
}
