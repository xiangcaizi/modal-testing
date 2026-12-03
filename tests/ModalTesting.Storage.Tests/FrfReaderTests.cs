using System.Globalization;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Storage.Formats;

namespace ModalTesting.Storage.Tests;

public class FrfReaderTests
{
    private readonly FrfReader reader = new();
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    [Fact]
    public async Task ReadsAnalyticalFixtureAndKeepsFirstDataRowWithEmbeddedHeader()
    {
        var result = (await reader.ReadFileAsync(Fixture("three-mode-metric.frf"))).ResolveUnit();
        Assert.Equal(5001, result.Samples.Count);
        Assert.Equal(0, result.MinimumFrequencyHz);
        Assert.Equal(5000, result.MaximumFrequencyHz);
        double ExpectedReal(double f) => new[] { (1280d, .015, .8), (640d, .025, 1.25), (2300d, .04, 2d) }
            .Sum(mode =>
            {
                var w = 2 * Math.PI * f; var wn = 2 * Math.PI * mode.Item1;
                var real = mode.Item3 * (wn * wn - w * w); var imaginary = 2 * mode.Item2 * mode.Item3 * wn * w;
                return real / (real * real + imaginary * imaginary);
            });
        Assert.InRange(Math.Abs(result.Samples[0].Value.Real / ExpectedReal(0) - 1), 0, 1e-12);
        Assert.InRange(Math.Abs(result.Samples[^1].Value.Real / ExpectedReal(5000) - 1), 0, 1e-12);
        Assert.Equal(FrfUnit.MetresPerNewton, result.SourceUnit);
        Assert.Equal(UnitOrigin.FileHeader, result.UnitOrigin);
    }

    [Fact]
    public async Task LegacyFileRequiresExplicitUnitAndMatchesMetricWhenSpecified()
    {
        var legacy = await reader.ReadFileAsync(Fixture("three-mode-legacy.frf"));
        Assert.Null(legacy.HeaderUnit);
        Assert.Throws<InvalidOperationException>(() => legacy.ResolveUnit());
        var resolved = legacy.ResolveUnit(FrfUnit.MetresPerNewton);
        var metric = (await reader.ReadFileAsync(Fixture("three-mode-metric.frf"))).ResolveUnit();
        Assert.Equal(UnitOrigin.UserSelection, resolved.UnitOrigin);
        Assert.Equal(metric.Samples, resolved.Samples);
    }

    [Fact]
    public async Task ImperialAndMetricReferenceCurvesAgreeAfterConversion()
    {
        var metric = (await reader.ReadFileAsync(Fixture("unit-metric.frf"))).ResolveUnit();
        var imperial = (await reader.ReadFileAsync(Fixture("unit-imperial.frf"))).ResolveUnit();
        Assert.Equal(900, metric.Samples.Count);
        Assert.Equal(metric.Samples.Count, imperial.Samples.Count);
        double errorSquared = 0, normSquared = 0;
        for (var i = 0; i < metric.Samples.Count; i++)
        {
            Assert.Equal(metric.Samples[i].FrequencyHz, imperial.Samples[i].FrequencyHz);
            errorSquared += Math.Pow((metric.Samples[i].Value - imperial.Samples[i].Value).Magnitude, 2);
            normSquared += Math.Pow(metric.Samples[i].Magnitude, 2);
        }
        // Generated text is rounded; permit 10 ppm relative L2 difference, not bitwise equality.
        Assert.InRange(Math.Sqrt(errorSquared / normSquared), 0, 1e-5);
    }

    [Theory]
    [InlineData("0 1 2\n1 bad 0", 2)]
    [InlineData("0 1 2\n1 NaN 0", 2)]
    [InlineData("0 1 2\n1 Infinity 0", 2)]
    [InlineData("0 1 2\n1 1e999 0", 2)]
    [InlineData("0 1 2\n0 2 3", 2)]
    [InlineData("1 1 2\n0 2 3", 2)]
    [InlineData("-1 1 2\n0 2 3", 1)]
    [InlineData("0 1 2\n1 2", 2)]
    [InlineData("0 1 2\n1 2 3 extra", 2)]
    [InlineData("0 1 2 Freq kHz Real m/N Imag m/N\n1 2 3", 1)]
    [InlineData("0 1 2 Freq Hz Real volts Imag volts\n1 2 3", 1)]
    [InlineData("0 1 2 Freq Hz Real m/N Imag in/lbf\n1 2 3", 1)]
    [InlineData("0 1 2 Freq Hz Real m/N Wrong m/N\n1 2 3", 1)]
    [InlineData("0 1 2\n1 2 3 Freq Hz Real m/N Imag m/N", 2)]
    [InlineData("0 1 2\n\n2 wrong 0", 3)]
    public void InvalidFileReportsPhysicalLineNumber(string contents, int expectedLine)
    {
        var error = Assert.Throws<FrfFormatException>(() => reader.Read(new StringReader(contents), "bad.frf"));
        Assert.Equal(expectedLine, error.LineNumber);
        Assert.Contains($"第 {expectedLine} 行", error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n\n")]
    [InlineData("0 1 2")]
    public void RejectsEmptyOrSinglePointFiles(string contents) =>
        Assert.Throws<FrfFormatException>(() => reader.Read(new StringReader(contents), "empty.frf"));

    [Fact]
    public void ParsesDecimalPointRegardlessOfSystemCultureAndAcceptsNonuniformGrid()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var result = reader.Read(new StringReader("\uFEFF\n 0.5\t1e-3\t-2E-3 Freq Hz Real um/N Imag μm/N\n 2.5 3 4\n 4 5 6\n"), "mixed.frf");
            Assert.Equal(3, result.Samples.Count);
            Assert.Equal(0.5, result.Samples[0].FrequencyHz);
            Assert.Equal(FrfUnit.MicrometresPerNewton, result.HeaderUnit);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Fact]
    public void ExplicitHeaderCannotBeOverridden()
    {
        var result = reader.Read(new StringReader("0 1 0 Freq Hz Real m/N Imag m/N\n1 1 0"), "metric.frf");
        Assert.Throws<InvalidOperationException>(() => result.ResolveUnit(FrfUnit.InchesPerPoundForce));
    }

    [Fact]
    public void SupportsCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => reader.Read(new StringReader("0 1 2\n1 2 3"), "sample", cancellation.Token));
    }

    [Fact]
    public void EnforcesLineAndPointLimits()
    {
        Assert.Throws<FrfFormatException>(() => reader.Read(new StringReader(new string('1', FrfReader.MaximumLineLength + 1)), "long"));
        var text = string.Join('\n', Enumerable.Range(0, FrfReader.MaximumPoints + 1).Select(i => $"{i} 1 0"));
        var error = Assert.Throws<FrfFormatException>(() => reader.Read(new StringReader(text), "large"));
        Assert.Equal(FrfReader.MaximumPoints + 1, error.LineNumber);
    }
}
