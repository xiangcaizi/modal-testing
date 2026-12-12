using System.Globalization;
using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Formats;
using ModalTesting.TestSupport;

namespace ModalTesting.Storage.Tests;

public sealed class ResultExportTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-export-").FullName;
    private readonly ResultExportWriter writer = new();
    private string FilePath(string name = "export.csv") => Path.Combine(directory, name);
    private static ModalProject Raw(FrfUnit? unit = null, string source = "fixture") => new(new FrequencyResponse(
        [new(0, Complex.Zero), new(1.25, new(1.2345678901234567, -9.876543210987654)), new(3, new(-.00000001, 4e-12))],
        unit ?? FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, source), null, null, new(0, 1.25, CurveKind.Real), null);
    private async Task<List<Dictionary<string, string>>> Csv(ModalProject project, ResultExportRequest request)
    {
        await writer.WriteFileAsync(FilePath(), ResultExport.Prepare(project, request), overwrite: true);
        return ExportCsv.Read(await File.ReadAllTextAsync(FilePath()));
    }
    [Theory] [InlineData("m/N")] [InlineData("mm/N")] [InlineData("um/N")] [InlineData("in/lbf")]
    [InlineData("m/s/N")] [InlineData("m/s^2/N")]
    public async Task FrfWithExplicitUnitRoundTripsSiAndFirstPoint(string symbol)
    {
        var unit = FrfUnit.Parse(symbol)!; var project = Raw(unit); var exported = ResultExport.Prepare(project, new(ExportSource.ImportedFrf, ExportContent.Curve, ExportFormat.Frf, unit));
        await writer.WriteFileAsync(FilePath("curve.frf"), exported);
        var imported = await new FrfReader().ReadFileAsync(FilePath("curve.frf")); Assert.Equal(unit, imported.HeaderUnit);
        var copy = imported.ResolveUnit(); Assert.Equal(3, copy.Samples.Count); Assert.Equal(0, copy.Samples[0].FrequencyHz);
        for (var i = 0; i < 3; i++) Assert.InRange((copy.Samples[i].Value - project.Frf!.Samples[i].Value).Magnitude, 0, Math.Max(1e-25, project.Frf.Samples[i].Magnitude * 1e-14));
    }
    [Fact]
    public async Task ExplicitUnitConversionAndFrequencySelectionDoNotFollowDisplayZoom()
    {
        var project = Raw(FrfUnit.MicrometresPerNewton);
        var all = await Csv(project, new(ExportSource.ImportedFrf, ExportContent.Curve, ExportFormat.Csv, FrfUnit.MillimetresPerNewton));
        Assert.Equal(3, all.Count); Assert.Equal("mm/N", all[1]["response_unit"]);
        Assert.Equal(project.Frf!.Samples[1].Value.Real / .001, all[1].Number("real")); Assert.Equal("", all[0]["phase_deg"]);
        var selected = await Csv(project, new(ExportSource.ImportedFrf, ExportContent.Curve, ExportFormat.Csv, MinimumHz: 1, MaximumHz: 3));
        Assert.Equal(2, selected.Count); Assert.Equal(1.25, selected[0].Number("frequency_hz"));
        Assert.Equal(3, project.Frf.Samples.Count); Assert.Equal(1.25, project.View!.MaximumHz);
        foreach (var unit in FrfUnit.All.Where(u => u.Quantity == FrfQuantity.DisplacementPerForce))
        {
            await writer.WriteFileAsync(FilePath("converted.frf"), ResultExport.Prepare(project, new(ExportSource.ImportedFrf, ExportContent.Curve, ExportFormat.Frf, unit)), true);
            var copy = (await new FrfReader().ReadFileAsync(FilePath("converted.frf"))).ResolveUnit();
            Assert.InRange((copy.Samples[1].Value - project.Frf.Samples[1].Value).Magnitude, 0, project.Frf.Samples[1].Magnitude * 1e-14);
        }
    }
    [Fact]
    public async Task InvalidH1AndUnavailableCoherenceRemainEmptyWhileFrfRejectsGaps()
    {
        var project = AnalyticSpectrum.CreateProject(gap: 120);
        var csv = await Csv(project, new(ExportSource.ImpactH1, ExportContent.Curve, ExportFormat.Csv));
        Assert.Equal(project.Spectra!.Bins.Count, csv.Count); Assert.Equal("", csv[120]["real"]); Assert.Equal("", csv[120]["imaginary"]);
        Assert.Equal("", csv[120]["magnitude"]); Assert.Equal("力谱不足", csv[120]["availability"]);
        Assert.Equal("", csv[119]["coherence"]); Assert.Contains("只有 1 条", csv[119]["warnings"]); Assert.Equal("m/s²/N", csv[119]["response_unit"]);
        Assert.Throws<ArgumentException>(() => ResultExport.Prepare(project, new(ExportSource.ImpactH1, ExportContent.Curve, ExportFormat.Frf)));
        await writer.WriteFileAsync(FilePath("h1.frf"), ResultExport.Prepare(project, new(ExportSource.ImpactH1, ExportContent.Curve, ExportFormat.Frf, MinimumHz: 100, MaximumHz: 119)));
        var frf = (await new FrfReader().ReadFileAsync(FilePath("h1.frf"))).ResolveUnit(); Assert.Equal(20, frf.Samples.Count);
        Assert.Equal(FrfUnit.AccelerationPerNewton, frf.SourceUnit); Assert.Equal(project.Spectra.Bins[110].H1!.Value, frf.Samples[10].Value);
    }
    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task JointCurveComparisonParametersAndChecksKeepSourceAndUnits(bool spectral)
    {
        var project = AnalyticSpectrum.AssessedProject(spectral, failed: true); var result = project.MultiMode!;
        var csv = await Csv(project, new(ExportSource.JointFit, ExportContent.Comparison, ExportFormat.Csv, FrfUnit.MicrometresPerNewton));
        Assert.Equal(result.Fit.Samples.Count, csv.Count); Assert.Equal(result.SourceFingerprint, csv[0]["input_fingerprint"]);
        Assert.Equal(spectral ? SpectralFitInput.Conversion : "", csv[0]["conversion"]);
        Assert.Equal(result.Fit.Samples[20].Value.Real / 1e-6, csv[20].Number("fitted_real"));
        Assert.Equal(result.Fit.ResidualSamples[20].Value.Imaginary / 1e-6, csv[20].Number("residual_imaginary"));
        Assert.Contains("1 次扰动检查未完成", csv[0]["warnings"]);
        var parameters = await Csv(project, new(ExportSource.JointFit, ExportContent.Parameters, ExportFormat.Csv));
        Assert.Equal(2, parameters.Count); Assert.Equal(.02, parameters[0].Number("damping_ratio")); Assert.Equal(2, parameters[0].Number("damping_percent"));
        Assert.Equal(result.Assessment!.Outcome, parameters[0]["assessment"]);
        Assert.Equal(result.Fit.Modes[1].StaticCompliance, parameters[1].Number("static_compliance_m_per_n"));
        Assert.False(parameters[0].ContainsKey("mass")); Assert.False(parameters[0].ContainsKey("stiffness"));
        var checks = await Csv(project, new(ExportSource.JointFit, ExportContent.Stability, ExportFormat.Csv));
        Assert.Equal(4, checks.Count); Assert.Equal("false", checks[2]["passed"]); Assert.Equal("", checks[2]["frequency_change_percent"]);
        Assert.Equal("频段不足", checks[2]["detail"]); Assert.Equal("true", checks[2]["automatic_seeds"]);
        Assert.Equal("未完成", checks[2]["check_status"]); Assert.Equal("通过", checks[0]["check_status"]);
        await writer.WriteFileAsync(FilePath("fit.frf"), ResultExport.Prepare(project, new(ExportSource.JointFit, ExportContent.Curve, ExportFormat.Frf)));
        Assert.Equal(result.Fit.Samples, (await new FrfReader().ReadFileAsync(FilePath("fit.frf"))).ResolveUnit().Samples);
    }
    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task SingleModeOutputsDoNotReuseImportedCmpParameters(bool spectral)
    {
        var p = AnalyticSpectrum.CreateProject(); var fit = AnalyticSpectrum.ExactFit(p.Spectra!);
        var project = spectral ? new ModalProject(null, null, null, null, null, p.Acquisition, p.SpectralOptions, p.Spectra, spectralFit: fit)
            : new ModalProject(fit.Fit.Input, null, fit.Fit, new(100, 140, CurveKind.Magnitude), null);
        var source = spectral ? ExportSource.ImpactFit : ExportSource.ImportedFit;
        var parameters = await Csv(project, new(source, ExportContent.Parameters, ExportFormat.Csv));
        Assert.Single(parameters); Assert.Equal(120, parameters[0].Number("frequency_hz")); Assert.Equal("", parameters[0]["initial_frequency_hz"]);
        var curve = await Csv(project, new(source, ExportContent.Curve, ExportFormat.Csv)); Assert.Equal(41, curve.Count);
        Assert.Equal("m/N", curve[0]["response_unit"]); Assert.Equal(SingleModeFitResult.Algorithm, curve[0]["algorithm"]);
    }
    [Theory] [InlineData("=1+2")] [InlineData(" +SUM(1,2)")] [InlineData("-cmd")] [InlineData("@SUM(1)")]
    [InlineData("\tformula")] [InlineData("＝1+1")]
    [InlineData("\uFEFF=1+2")]
    public async Task ExternalTextCannotBecomeFormulaWhileNegativeNumbersStayNumeric(string text)
    {
        var source = text + ",\"样例\"\r\n第二行";
        var rows = await Csv(Raw(source: source), new(ExportSource.ImportedFrf, ExportContent.Curve, ExportFormat.Csv));
        Assert.Equal("'" + source, rows[0]["source"]); Assert.True(rows[1].Number("imaginary") < 0);
    }
    [Fact]
    public async Task CsvUsesBomInvariantNumbersAndEscapesTextWithoutChangingSafeText()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var rows = await Csv(Raw(source: "中文,\"引号\"\r\n下一行"), new(ExportSource.ImportedFrf, ExportContent.Curve, ExportFormat.Csv));
            Assert.Equal("1.25", rows[1]["frequency_hz"]); Assert.Equal("中文,\"引号\"\r\n下一行", rows[1]["source"]);
            Assert.Equal(new byte[] { 239, 187, 191 }, (await File.ReadAllBytesAsync(FilePath())).Take(3));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }
    [Theory] [InlineData("unit")] [InlineData("band")] [InlineData("format")] [InlineData("missing")] [InlineData("content")]
    public void InvalidSelectionIsRejected(string kind)
    {
        var request = kind switch
        {
            "unit" => new ResultExportRequest(ExportSource.ImportedFrf, ExportContent.Curve, ExportFormat.Csv, FrfUnit.AccelerationPerNewton),
            "band" => new(ExportSource.ImportedFrf, ExportContent.Curve, ExportFormat.Csv, MinimumHz: 4),
            "format" => new(ExportSource.ImportedFrf, ExportContent.Parameters, ExportFormat.Frf),
            "missing" => new(ExportSource.JointFit, ExportContent.Curve, ExportFormat.Csv),
            _ => new(ExportSource.ImportedFrf, ExportContent.Parameters, ExportFormat.Csv)
        };
        Assert.Throws<ArgumentException>(() => ResultExport.Prepare(Raw(), request));
    }
    [Theory] [InlineData("cancel")] [InlineData("locked")] [InlineData("exists")] [InlineData("overflow")]
    public async Task FailedExportPreservesExistingDestinationAndCleansTemporaryFiles(string failure)
    {
        var path = FilePath(); await File.WriteAllTextAsync(path, "previous contents");
        var p = failure == "overflow" ? new ModalProject(new FrequencyResponse([new(0, new(1e303, 0)), new(1, new(1e303, 0))], FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, "large"), null, null, new(0, 1, CurveKind.Real), null) : Raw();
        var export = ResultExport.Prepare(p, new(ExportSource.ImportedFrf, ExportContent.Curve, ExportFormat.Csv, failure == "overflow" ? FrfUnit.MicrometresPerNewton : null));
        using (var held = failure == "locked" ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None) : null)
            await Assert.ThrowsAnyAsync<Exception>(() => writer.WriteFileAsync(path, export, failure != "exists", new CancellationToken(failure == "cancel")));
        Assert.Equal("previous contents", await File.ReadAllTextAsync(path)); Assert.Single(Directory.GetFiles(directory));
    }
    [Fact]
    public async Task WrongExtensionFailsAndExplicitOverwriteReplacesCompletely()
    {
        var export = ResultExport.Prepare(Raw(), new(ExportSource.ImportedFrf, ExportContent.Curve, ExportFormat.Csv));
        await Assert.ThrowsAsync<ArgumentException>(() => writer.WriteFileAsync(FilePath("wrong.mtproj"), export));
        await File.WriteAllTextAsync(FilePath(), "old"); await writer.WriteFileAsync(FilePath(), export, overwrite: true);
        Assert.Equal(3, ExportCsv.Read(await File.ReadAllTextAsync(FilePath())).Count); Assert.Single(Directory.GetFiles(directory));
    }
    [Theory] [InlineData(true)] [InlineData(false)]
    public async Task CancellationDuringWriteAndSizeLimitNeverReplaceTheExistingFile(bool cancel)
    {
        var p = new ModalProject(new FrequencyResponse(Enumerable.Range(0, 200000).Select(i => new FrfSample(i, new(i + .5, -i - .25))),
            FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, new string('x', 500)), null, null, new(0, 199999, CurveKind.Real), null);
        var export = ResultExport.Prepare(p, new(ExportSource.ImportedFrf, ExportContent.Curve, ExportFormat.Csv));
        var path = FilePath(); await File.WriteAllTextAsync(path, "previous"); using var token = new CancellationTokenSource();
        var writing = writer.WriteFileAsync(path, export, true, token.Token);
        if (cancel)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (!Directory.GetFiles(directory, "*.tmp").Any() && !writing.IsCompleted && DateTime.UtcNow < deadline) await Task.Delay(1);
            token.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => writing);
        }
        else await Assert.ThrowsAsync<ArgumentException>(() => writing);
        Assert.Equal("previous", await File.ReadAllTextAsync(path)); Assert.Single(Directory.GetFiles(directory));
    }
    public void Dispose() { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
}
