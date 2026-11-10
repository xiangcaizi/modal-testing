using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Formats;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed class ResultExportWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("export-workflow-").FullName;
    private string PathFor(string filename) => Path.Combine(directory, filename);
    private static string Fixture => Path.Combine(AppContext.BaseDirectory, "Fixtures", "overlapping-modes.frf");
    private static void Source(MainWindowViewModel model, ExportSource source) => model.SelectedExportSource = model.ExportSources.Single(s => s.Kind == source);
    private static void Content(MainWindowViewModel model, ExportContent content) => model.SelectedExportContent = model.ExportContents.Single(c => c.Kind == content);

    [Fact]
    public async Task ExportIsIndependentOfZoomAndDoesNotChangeSavedStateOrUnits()
    {
        var model = new MainWindowViewModel(); Assert.False(model.CanExport); Assert.Empty(model.ExportSources);
        await model.ImportAsync(Fixture, _ => null); model.StartFrequency = "450"; model.EndFrequency = "550"; model.ApplyRangeCommand.Execute(null);
        Assert.True(await model.SaveProjectAsync(PathFor("saved.mtproj"))); var input = model.Data; var projectPath = model.ProjectPath;
        model.SelectedExportUnit = FrfUnit.MicrometresPerNewton;
        Assert.True(await model.ExportResultsAsync(PathFor("raw.csv")), model.ErrorMessage);
        var rows = ExportCsv.Read(await File.ReadAllTextAsync(PathFor("raw.csv"))); Assert.Equal(model.Data!.Samples.Count, rows.Count);
        Assert.Equal("μm/N", rows[0]["response_unit"]); Assert.Same(input, model.Data); Assert.False(model.IsDirty); Assert.Equal(projectPath, model.ProjectPath);
        model.ExportMinimum = "470"; model.ExportMaximum = "530";
        model.SelectedExportFormat = model.ExportFormats.Single(f => f.Kind == ExportFormat.Frf);
        Assert.True(await model.ExportResultsAsync(PathFor("band.frf")), model.ErrorMessage);
        var band = (await new FrfReader().ReadFileAsync(PathFor("band.frf"))).ResolveUnit(); Assert.Equal(470, band.MinimumFrequencyHz); Assert.Equal(530, band.MaximumFrequencyHz);
        Assert.False(model.IsDirty); Assert.Equal(450, model.CaptureProject().View!.MinimumHz);
    }
    [Fact]
    public async Task ReopenedAutomaticResultExportsCurveParametersChecksAndComparison()
    {
        var model = new MainWindowViewModel(); await model.ImportAsync(Fixture, _ => null); await model.AssistMultiModeAsync();
        Assert.True(await model.SaveProjectAsync(PathFor("joint.mtproj"))); var copy = new MainWindowViewModel(); Assert.True(await copy.OpenProjectAsync(PathFor("joint.mtproj")));
        Source(copy, ExportSource.JointFit); Assert.False(copy.CanEditExportRange); Assert.Equal(4, copy.ExportContents.Count);
        copy.MultiMinimum = "600"; copy.MultiSeeds = "bad pending input";
        Assert.DoesNotContain(copy.ExportContents,c=>c.Kind==ExportContent.ModePairs);
        Assert.Throws<ArgumentException>(()=>ResultExport.Prepare(copy.CaptureProject(),new(ExportSource.JointFit,ExportContent.ModePairs,ExportFormat.Csv)));
        foreach (var content in new[]{ExportContent.Curve,ExportContent.Parameters,ExportContent.Stability,ExportContent.Comparison})
        {
            Content(copy, content); Assert.True(await copy.ExportResultsAsync(PathFor(content + ".csv")), copy.ErrorMessage);
            var rows = ExportCsv.Read(await File.ReadAllTextAsync(PathFor(content + ".csv")));
            Assert.Equal(350, rows[0].Number("band_minimum_hz")); Assert.Equal(copy.MultiMode!.SourceFingerprint, rows[0]["input_fingerprint"]);
            Assert.False(copy.IsDirty);
        }
        Content(copy, ExportContent.Curve); copy.SelectedExportFormat = copy.ExportFormats.Single(f => f.Kind == ExportFormat.Frf);
        Assert.True(await copy.ExportResultsAsync(PathFor("joint.frf")), copy.ErrorMessage);
        Assert.Equal(copy.MultiMode!.Fit.Samples, (await new FrfReader().ReadFileAsync(PathFor("joint.frf"))).ResolveUnit().Samples);
        copy.ClearMultiModeCommand.Execute(null); Assert.DoesNotContain(copy.ExportSources, s => s.Kind == ExportSource.JointFit);
        Assert.Single(copy.ExportContents); Assert.Equal(ExportSource.ImportedFrf, copy.SelectedExportSource!.Kind);
        copy.NewProject(); Assert.False(copy.CanExport); Assert.Empty(copy.ExportSources);
    }
    [Fact]
    public async Task H1AndConvertedFitRemainSeparateQuantitiesAndInvalidateWithSource()
    {
        await new ProjectStore().SaveFileAsync(PathFor("spectral.mtproj"), AnalyticSpectrum.AssessedProject(true));
        var model = new MainWindowViewModel(); Assert.True(await model.OpenProjectAsync(PathFor("spectral.mtproj")));
        Source(model, ExportSource.ImpactH1); Assert.Single(model.ExportUnits); Assert.Equal(FrfUnit.AccelerationPerNewton, model.SelectedExportUnit);
        Assert.True(await model.ExportResultsAsync(PathFor("h1.csv"))); var raw = ExportCsv.Read(await File.ReadAllTextAsync(PathFor("h1.csv")));
        Assert.Equal("m/s²/N", raw[0]["response_unit"]); Assert.Equal(model.Spectra!.Bins.Count, raw.Count);
        Source(model, ExportSource.JointFit); Assert.Equal(FrfUnit.MetresPerNewton, model.SelectedExportUnit);
        Assert.True(await model.ExportResultsAsync(PathFor("converted.csv"))); var derived = ExportCsv.Read(await File.ReadAllTextAsync(PathFor("converted.csv")));
        Assert.Equal("m/N", derived[0]["response_unit"]); Assert.Equal(SpectralFitInput.Conversion, derived[0]["conversion"]);
        model.RemovePreTriggerMean = !model.RemovePreTriggerMean; Assert.False(model.CanExport); Assert.Empty(model.ExportSources);
        Assert.False(await model.ExportResultsAsync(PathFor("stale.csv"))); Assert.False(File.Exists(PathFor("stale.csv")));
    }
    [Fact]
    public async Task FailuresAndCancellationPreserveCurrentProjectAndDestination()
    {
        var model = new MainWindowViewModel(); await model.ImportAsync(Fixture, _ => null); Assert.True(model.IsDirty); var data = model.Data;
        var target = PathFor("keep.csv"); await File.WriteAllTextAsync(target, "keep");
        model.ExportMinimum = "invalid"; Assert.False(model.ValidateExportSelection()); Assert.False(await model.ExportResultsAsync(target, true));
        model.ExportMinimum = "350"; Assert.False(await model.ExportResultsAsync(target, true, new(true)));
        Assert.Equal("keep", await File.ReadAllTextAsync(target)); Assert.Same(data, model.Data); Assert.True(model.IsDirty); Assert.False(model.IsBusy);
        Assert.False(await model.ExportResultsAsync(target)); Assert.Contains("已存在", model.ErrorMessage);
    }
    public void Dispose() { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
}
