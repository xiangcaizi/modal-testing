using System.Numerics;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Formats;
using Xunit.Abstractions;

namespace ModalTesting.Numerics.Tests;

public class IsolatedModeFitterTests(ITestOutputHelper output)
{
    private readonly IsolatedModeFitter fitter = new();
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    // Independent dimensional mass-spring equation, not the normalized fitting implementation.
    private static FrequencyResponse Spring(double fn = 500, double zeta = 0.02, double mass = 2, double sign = 1,
        int count = 801, double low = 0.6, double high = 1.4, double amplitudeScale = 1, bool nonuniform = false)
    {
        var wn = 2 * Math.PI * fn;
        var k = mass * wn * wn;
        var c = 2 * zeta * mass * wn;
        var samples = Enumerable.Range(0, count).Select(i =>
        {
            var t = (double)i / (count - 1);
            var f = fn * (low + (high - low) * (nonuniform ? Math.Pow(t, 1.15) : t));
            var w = 2 * Math.PI * f;
            return new FrfSample(f, amplitudeScale * (sign / new Complex(k - mass * w * w, c * w) + new Complex(2e-9, -1e-9)));
        });
        return new FrequencyResponse(samples, FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, "independent-spring");
    }

    [Theory]
    [InlineData(63.7, 0.005, 0.3, 1)]
    [InlineData(503.25, 0.02, 2, 1)]
    [InlineData(1270.3, 0.05, 0.6, -1)]
    [InlineData(2380.75, 0.08, 4, 1)]
    public void RecoversIndependentNoiselessTruth(double fn, double zeta, double mass, double sign)
    {
        var data = Spring(fn, zeta, mass, sign);
        var fit = fitter.Fit(data, data.MinimumFrequencyHz, data.MaximumFrequencyHz);
        Assert.InRange(Math.Abs(fit.FrequencyHz / fn - 1), 0, 1e-6);
        Assert.InRange(Math.Abs(fit.DampingRatio / zeta - 1), 0, 1e-5);
        var expectedCompliance = sign / (mass * Math.Pow(2 * Math.PI * fn, 2));
        Assert.InRange(Math.Abs(fit.StaticCompliance / expectedCompliance - 1), 0, 1e-5);
        Assert.InRange((fit.Background - new Complex(2e-9, -1e-9)).Magnitude, 0, Math.Abs(expectedCompliance) * 1e-7);
        Assert.InRange(fit.RelativeError, 0, 1e-6);
        Assert.False(fit.NeedsReview, string.Join(";", fit.Warnings));
        Assert.Same(data, fit.Input);
    }

    [Theory]
    [InlineData("isolated-mode-clean.frf", 1e-6, 1e-5, 1e-6)]
    [InlineData("isolated-mode-noisy.frf", 0.005, 0.05, 0.05)]
    public async Task FitsFilesAgainstIndependentPythonManifest(string name, double frequencyTolerance, double dampingTolerance, double errorTolerance)
    {
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Fixture("manifest.json")));
        var truth = manifest.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("file").GetString() == name).GetProperty("truth");
        var data = (await new FrfReader().ReadFileAsync(Fixture(name))).ResolveUnit();
        var fit = fitter.Fit(data, 350, 650);
        output.WriteLine(FormattableString.Invariant($"{name}: fn={fit.FrequencyHz:G12} Hz; damping={fit.DampingPercent:G12}%; error={fit.RelativeErrorPercent:G12}%; variation_error={100 * fit.VariationError:G12}%; review={fit.NeedsReview}"));
        Assert.InRange(Math.Abs(fit.FrequencyHz / truth.GetProperty("frequency_hz").GetDouble() - 1), 0, frequencyTolerance);
        Assert.InRange(Math.Abs(fit.DampingRatio / truth.GetProperty("damping_ratio").GetDouble() - 1), 0, dampingTolerance);
        Assert.InRange(fit.RelativeError, 0, errorTolerance);
        Assert.False(fit.NeedsReview, string.Join(";", fit.Warnings));
    }

    [Theory]
    [InlineData(1e-100)]
    [InlineData(1e100)]
    public void NormalizationHandlesDifferentAmplitudeScales(double scale)
    {
        var data = Spring(amplitudeScale: scale, nonuniform: true);
        var fit = fitter.Fit(data, data.MinimumFrequencyHz, data.MaximumFrequencyHz);
        Assert.InRange(Math.Abs(fit.FrequencyHz / 500 - 1), 0, 1e-6);
        Assert.InRange(fit.RelativeError, 0, 1e-6);
    }

    [Fact]
    public async Task OverlappingModesProduceReviewWarningInsteadOfClaimingASingleMode()
    {
        var data = (await new FrfReader().ReadFileAsync(Fixture("overlapping-modes.frf"))).ResolveUnit();
        var fit = fitter.Fit(data, 350, 650);
        output.WriteLine(FormattableString.Invariant($"overlap: fn={fit.FrequencyHz:G12} Hz; error={fit.RelativeErrorPercent:G12}%; review={fit.NeedsReview}"));
        Assert.True(fit.NeedsReview);
        Assert.True(fit.RelativeError > 0.05);
    }

    [Fact]
    public void SparseOrTruncatedPeakProducesQualityWarning()
    {
        foreach (var data in new[] { Spring(zeta: 0.005, count: 81), Spring(low: 0.99, high: 1.01) })
        {
            var fit = fitter.Fit(data, data.MinimumFrequencyHz, data.MaximumFrequencyHz);
            Assert.True(fit.NeedsReview);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void NarrowParameterBoundsDoNotTruncateTheMeasuredResonance(double sign)
    {
        var data = Spring(sign: sign);
        var search = new LocalModalSearchSettings([new("1", 495, 505, .001, .1)]);
        var fit = fitter.Fit(data, 300, 700, searchSettings: search);
        Assert.InRange(Math.Abs(fit.FrequencyHz - 500), 0, 1e-4);
        Assert.InRange(Math.Abs(fit.DampingRatio - .02), 0, 1e-6);
        Assert.Equal(sign, Math.Sign(fit.StaticCompliance));
        Assert.InRange(fit.RelativeError, 0, 1e-6);
        Assert.DoesNotContain(fit.Warnings, w => w.Contains("覆盖共振两侧"));

        var truncated = fitter.Fit(data, 495, 505,
            searchSettings: new LocalModalSearchSettings([new("1", 496, 504, .001, .1)]));
        Assert.Contains(truncated.Warnings, w => w.Contains("覆盖共振两侧"));
    }

    [Fact]
    public void FlatZeroUnsupportedQuantityAndInvalidRangesAreRejected()
    {
        var data = Spring();
        foreach (var range in new[] { (0d, 650d), (650d, 350d), (double.NaN, 650d), (300d, 800d), (350d, 351d), (501d, 650d) })
            Assert.Throws<ArgumentException>(() => fitter.Fit(data, range.Item1, range.Item2));
        foreach (var value in new[] { Complex.Zero, Complex.One })
        {
            var flat = new FrequencyResponse(Enumerable.Range(1, 21).Select(i => new FrfSample(i, value)), FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, "flat");
            Assert.Throws<ArgumentException>(() => fitter.Fit(flat, 1, 21));
        }
        var accel = new FrequencyResponse(data.Samples, FrfUnit.AccelerationPerNewton, UnitOrigin.FileHeader, "acceleration");
        Assert.Throws<ArgumentException>(() => fitter.Fit(accel, 350, 650));
    }

    [Fact]
    public async Task HonorsCancellationAndRejectsOversizedBand()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fitter.FitAsync(Spring(), 350, 650, cancellation.Token));
        var data = Spring(count: IsolatedModeFitter.MaximumSamples + 1);
        Assert.Throws<ArgumentException>(() => fitter.Fit(data, data.MinimumFrequencyHz, data.MaximumFrequencyHz));
    }

    [Fact]
    public async Task AnalyticalThreeModeLocalBandRunsWithoutUsingCmpAsTruth()
    {
        var data = (await new FrfReader().ReadFileAsync(Fixture("three-mode-metric.frf"))).ResolveUnit();
        var fit = fitter.Fit(data, 1150, 1400);
        output.WriteLine(FormattableString.Invariant($"Analytical 1150-1400: fn={fit.FrequencyHz:G12} Hz; damping={fit.DampingPercent:G12}%; error={fit.RelativeErrorPercent:G12}%; review={fit.NeedsReview}"));
        Assert.InRange(fit.FrequencyHz, 1200, 1350);
        Assert.InRange(fit.DampingRatio, 0.005, 0.1);
        Assert.Equal(251, fit.Samples.Count);
        Assert.All(fit.Samples, p => Assert.True(double.IsFinite(p.Magnitude)));
    }

    [Fact]
    public void ResidualsAreComplexDifferencesAndResultCollectionsAreImmutable()
    {
        var data = Spring();
        var fit = fitter.Fit(data, 350, 650);
        var measured = data.Samples.Where(p => p.FrequencyHz >= 350 && p.FrequencyHz <= 650).ToArray();
        for (var i = 0; i < fit.Samples.Count; i++)
            Assert.Equal(measured[i].Value - fit.Samples[i].Value, fit.ResidualSamples[i].Value);
        Assert.Throws<NotSupportedException>(() => ((IList<FrfSample>)fit.Samples)[0] = default);
    }

    [Fact]
    public void WrongPhaseConventionCannotPassQualityChecks()
    {
        var source = Spring();
        var conjugate = new FrequencyResponse(source.Samples.Select(p => new FrfSample(p.FrequencyHz, Complex.Conjugate(p.Value))),
            FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, "conjugate");
        try { Assert.True(fitter.Fit(conjugate, 350, 650).NeedsReview); }
        catch (ArgumentException) { /* A boundary/nonconvergence rejection is also appropriate. */ }
    }
}
