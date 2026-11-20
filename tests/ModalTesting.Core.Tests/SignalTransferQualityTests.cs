using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Core.Tests;
public class SignalTransferQualityTests
{
    private static SignalTransferSpectrum Spectrum(int overlap, SignalWindow window, int segments = 10, bool overload = false)
    {
        var header = SignalTransferFixture.Header(); var n = SignalTransferFixture.N; var hop = n * (100 - overlap) / 100;
        var options = SignalTransferFixture.Options(header, n + (long)(segments - 1) * hop) with { Window = window, OverlapPercent = overlap };
        return new(new(header, new(options.SampleCount, header.StartedUtc.AddSeconds(100), SignalCompletion.Stopped, ""), options, 0, new string('A', 64), overload ? 1 : 0, 0),
            Enumerable.Repeat(new SpectralDensity(1, 5, new(2, 0)), n / 2 + 1));
    }
    [Theory]
    [InlineData(0, SignalWindow.Hann, 10)]
    [InlineData(0, SignalWindow.Rectangular, 10)]
    [InlineData(50, SignalWindow.Rectangular, 6.896551724137931)]
    [InlineData(50, SignalWindow.Hann, 9.523809523809524)]
    public void EffectiveAveragesCorrectWindowOverlap(int overlap, SignalWindow window, double expected)
    {
        var q = Spectrum(overlap, window).Quality;
        Assert.InRange(Math.Abs(q.EffectiveAverages - expected), 0, 1e-10);
        Assert.Equal(10, q.Segments); Assert.Null(q.Variances[0]); Assert.Null(q.Variances[^1]);
        Assert.InRange(Math.Abs(q.Variances[100]!.Value - 1 / expected), 0, 1e-10);
        Assert.Contains("不是", q.Summary);
    }
    [Fact]
    public void InsufficientAveragesAndOverloadsDoNotInventVariance()
    {
        foreach (var s in new[] { Spectrum(0, SignalWindow.Hann, 1), Spectrum(0, SignalWindow.Hann, 3), Spectrum(0, SignalWindow.Hann, overload: true) })
        { Assert.NotEmpty(s.Quality.UnavailableReason); Assert.All(s.Quality.Variances, v => Assert.Null(v)); }
    }
    [Fact]
    public void QualityDoesNotChangeHistoricalSpectrumFingerprint()
    {
        var original = SignalTransferFixture.Spectrum(); var before = original.Fingerprint;
        _ = original.Quality.Summary;
        Assert.Equal(before, new SignalTransferSpectrum(original.Source, original.Bins.Select(b => b.Density)).Fingerprint);
    }
}
