using System.Globalization;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Storage.Formats;

namespace ModalTesting.Storage.Tests;

public class CmpReaderTests
{
    private const string Valid = "MODES 1\nPNTS 1\nREALM 1\nWN 100\nZETA 0.02\nMASS 1\nSTIFK 400000\nLOCNS 0\nMODSH -1\nMETRIC";
    private readonly CmpReader reader = new();
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
    private CmpImport Read(string contents) => reader.Read(new StringReader(contents), "test.cmp");

    [Fact]
    public async Task ReadsThreeOriginalModesInFileOrderWithoutChangingFrequencyOrDamping()
    {
        var data = (await reader.ReadFileAsync(Fixture("three-mode-metric.cmp"))).ResolveUnit();
        Assert.Equal(3, data.Modes.Count);
        Assert.Single(data.LocationsMetres);
        Assert.Equal(new[] { 1280d, 640, 2300 }, data.Modes.Select(m => m.FrequencyHz));
        Assert.Equal(1.5, data.Modes[0].DampingPercent, 12);
        Assert.Equal(.8, data.Modes[0].Mass);
        Assert.InRange(Math.Abs(data.Modes[2].Stiffness!.Value / (2 * Math.Pow(2 * Math.PI * 2300, 2)) - 1), 0, 1e-12);
        Assert.Equal(-1, data.Modes[1].Shape[0]);
        Assert.Equal(CmpUnitSystem.Metric, data.SourceUnit);
        Assert.Equal(UnitOrigin.FileHeader, data.UnitOrigin);
        Assert.Equal(Path.GetFullPath(Fixture("three-mode-metric.cmp")), data.Source);
    }

    [Fact]
    public async Task MetricAndImperialSamplesAgreeWithinReferenceConversionRounding()
    {
        var metric = (await reader.ReadFileAsync(Fixture("unit-metric.cmp"))).ResolveUnit();
        var imperial = (await reader.ReadFileAsync(Fixture("unit-imperial.cmp"))).ResolveUnit();
        var a = metric.Modes[0];
        var b = imperial.Modes[0];
        Assert.Equal(a.FrequencyHz, b.FrequencyHz);
        Assert.Equal(a.DampingRatio, b.DampingRatio);
        Assert.Equal(a.Shape, b.Shape);
        Assert.InRange(Math.Abs(a.Mass!.Value - b.Mass!.Value) / Math.Abs(a.Mass.Value), 0, 1e-6);
        Assert.InRange(Math.Abs(a.Stiffness!.Value - b.Stiffness!.Value) / Math.Abs(a.Stiffness.Value), 0, 1e-6);
        Assert.Equal(2 / .45359237, imperial.OriginalModes[0].Mass!.Value, 12);
    }

    [Fact]
    public async Task KeepsSignedCrossResponseParameters()
    {
        var data = (await reader.ReadFileAsync(Fixture("cross-metric.cmp"))).ResolveUnit();
        Assert.Equal(-2.5, data.Modes[0].Mass);
        Assert.InRange(Math.Abs(data.Modes[0].Stiffness!.Value / (-2.5 * Math.Pow(2 * Math.PI * 180, 2)) - 1), 0, 1e-12);
        Assert.Equal(-.4, data.Modes[0].Shape[0]);
    }

    [Theory]
    [InlineData("single-legacy.cmp", 1, 1)]
    [InlineData("multi-point-legacy.cmp", 6, 2)]
    public async Task LegacyFilesRequireExplicitUnits(string name, int modes, int points)
    {
        var import = await reader.ReadFileAsync(Fixture(name));
        Assert.Null(import.DeclaredUnit);
        Assert.Throws<InvalidOperationException>(() => import.ResolveUnit());
        var data = import.ResolveUnit(CmpUnitSystem.Metric);
        Assert.Equal(modes, data.Modes.Count);
        Assert.Equal(points, data.LocationsMetres.Count);
        Assert.Equal(UnitOrigin.UserSelection, data.UnitOrigin);
        if (points == 2)
        {
            Assert.All(data.Modes, m => { Assert.Null(m.Mass); Assert.Null(m.Stiffness); Assert.Equal(2, m.Shape.Count); });
            Assert.Equal(0.025, data.LocationsMetres[1]);
            Assert.Equal(new[] { 1d, -.5 }, data.Modes[0].Shape);
            Assert.Equal(new[] { .25, 1.5 }, data.Modes[^1].Shape);
        }
    }

    [Theory]
    [InlineData("MODES 1", "MODES 0", 1)]
    [InlineData("MODES 1", "MODES 1.0", 1)]
    [InlineData("MODES 1", "MODES 10001", 1)]
    [InlineData("PNTS 1", "PNTS -1", 2)]
    [InlineData("REALM 1", "REALM 0", 3)]
    [InlineData("WN 100", "WN 0", 4)]
    [InlineData("WN 100", "WN NaN", 4)]
    [InlineData("WN 100", "WN 1e999", 4)]
    [InlineData("ZETA 0.02", "ZETA -0.1", 5)]
    [InlineData("ZETA 0.02", "ZETA 2", 5)]
    [InlineData("ZETA 0.02", "ZETA 0,02", 5)]
    [InlineData("MASS 1", "MASS Infinity", 6)]
    [InlineData("STIFK 400000\n", "", 7)]
    [InlineData("MASS 1\n", "", 6)]
    [InlineData("LOCNS 0", "LOCNS bad", 8)]
    [InlineData("MODSH -1", "MODSH 1,2", 9)]
    [InlineData("MODSH -1", "MODSH NaN", 9)]
    [InlineData("MODSH -1", "MODSH", 9)]
    [InlineData("METRIC", "UNKNOWN", 10)]
    [InlineData("METRIC", "METRIC extra", 10)]
    [InlineData("METRIC", "METRIC\nIMPERIAL", 11)]
    [InlineData("WN 100", "WN 100\nWN 101", 5)]
    [InlineData("WN 100", "WN 100 extra", 4)]
    public void RejectsMalformedInputWithPhysicalLine(string find, string replacement, int line)
    {
        var error = Assert.Throws<CmpFormatException>(() => Read(Valid.Replace(find, replacement)));
        Assert.Equal(line, error.LineNumber);
        Assert.Contains($"第 {line} 行", error.Message);
    }

    [Fact]
    public void RejectsEmptyTruncatedAndExtraModeFiles()
    {
        Assert.Equal(1, Assert.Throws<CmpFormatException>(() => Read("")).LineNumber);
        Assert.Equal(9, Assert.Throws<CmpFormatException>(() => Read(string.Join('\n', Valid.Split('\n').Take(8)))).LineNumber);
        Assert.Throws<CmpFormatException>(() => Read(Valid.Replace("MODES 1", "MODES 2")));
        Assert.Throws<CmpFormatException>(() => Read(Valid.Replace("METRIC", "MODSH 2\nMETRIC")));
        Assert.Equal(6, Assert.Throws<CmpFormatException>(() => Read(Valid.Replace("ZETA 0.02", "\nZETA bad"))).LineNumber);
    }

    [Fact]
    public void AcceptsWhitespaceBomScientificNumbersAndModeMajorShapeRows()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var data = Read("\uFEFF\nMODES\t2\nPNTS 3\nREALM 1\nWN 2e2\nZETA 2e-2\nWN 100\nZETA 0\nLOCNS 0\nLOCNS 10\nLOCNS 20\nMODSH 1, 2, -3\nMODSH 4,5,6\nMETRIC\n\n").ResolveUnit();
            Assert.Equal(200, data.Modes[0].FrequencyHz);
            Assert.Equal(100, data.Modes[1].FrequencyHz); // Preserve file order, not frequency sorting.
            Assert.Equal(new[] { 1d, 2, -3 }, data.Modes[0].Shape);
            Assert.Equal(new[] { 4d, 5, 6 }, data.Modes[1].Shape);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Fact]
    public void RejectsUnitOverrideAndHonorsCancellationAndLimits()
    {
        Assert.Throws<InvalidOperationException>(() => Read(Valid).ResolveUnit(CmpUnitSystem.Imperial));
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => reader.Read(new StringReader(Valid), "cancel.cmp", cancel.Token));
        Assert.Throws<CmpFormatException>(() => Read(new string('x', CmpReader.MaximumLineLength + 1)));
        Assert.Throws<CmpFormatException>(() => Read("MODES 1000\nPNTS 1000\nREALM 1"));
        Assert.Throws<CmpFormatException>(() => Read(Valid.Replace("PNTS 1", "PNTS 10001")));
    }

    [Fact]
    public async Task RejectsOversizedFileBeforeParsing()
    {
        var path = Path.Combine(Path.GetTempPath(), $"cmp-large-{Guid.NewGuid():N}.cmp");
        try
        {
            using (var stream = File.Create(path)) stream.SetLength(CmpReader.MaximumFileBytes + 1);
            var error = await Assert.ThrowsAsync<CmpFormatException>(() => reader.ReadFileAsync(path));
            Assert.Equal(0, error.LineNumber);
        }
        finally { File.Delete(path); }
    }
}
