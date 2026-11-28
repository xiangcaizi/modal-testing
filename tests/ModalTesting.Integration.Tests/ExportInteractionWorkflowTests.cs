using System.Globalization;
using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed class ExportRangeWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("export-range-").FullName;
    [Theory]
    [InlineData("", "650")][InlineData("NaN", "650")][InlineData("350", "Infinity")]
    [InlineData("349", "650")][InlineData("350", "651")][InlineData("400", "400")]
    [InlineData("350.1", "350.2")][InlineData("350", "350.1")]
    public async Task InvalidRangeDisablesExportAndCorrectionRestoresIt(string low, string high)
    {
        var vm = new MainWindowViewModel();
        await vm.ImportAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "overlapping-modes.frf"), _ => null);
        Assert.True(await vm.SaveProjectAsync(Path.Combine(directory, "saved.mtproj")));
        var source = vm.Data; var validLow = vm.ExportMinimum; var validHigh = vm.ExportMaximum;
        vm.ExportMinimum = low; vm.ExportMaximum = high;
        Assert.False(vm.CanExport); Assert.NotEmpty(vm.ExportSelectionError); Assert.True(vm.CanGenerateReport); Assert.False(vm.ValidateExportSelection());
        vm.ExportMinimum = validLow; vm.ExportMaximum = validHigh;
        Assert.True(vm.CanExport); Assert.Empty(vm.ExportSelectionError); Assert.True(vm.CanGenerateReport); Assert.True(vm.ValidateExportSelection());
        Assert.False(vm.IsDirty); Assert.Same(source, vm.Data); vm.DisposeSignals();
    }
    [Fact]
    public async Task H1GapBlocksFrfButAllowsCsvAndValidSubrange()
    {
        var path = Path.Combine(directory, "h1.mtproj");
        await new ProjectStore().SaveFileAsync(path, AnalyticSpectrum.CreateProject(gap: 10));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(path));
        vm.SelectedExportSource = vm.ExportSources.Single(s => s.Kind == ExportSource.ImpactH1);
        Assert.True(vm.CanExport);
        vm.SelectedExportFormat = vm.ExportFormats.Single(f => f.Kind == ExportFormat.Frf);
        Assert.False(vm.CanExport); Assert.False(vm.ValidateExportSelection());
        vm.SelectedExportFormat = vm.ExportFormats.Single(f => f.Kind == ExportFormat.Csv);
        Assert.True(vm.CanExport); Assert.True(vm.ValidateExportSelection());
        vm.SelectedExportFormat = vm.ExportFormats.Single(f => f.Kind == ExportFormat.Frf);
        vm.ExportMinimum = vm.Spectra!.Bins[20].FrequencyHz.ToString("R", CultureInfo.InvariantCulture);
        vm.ExportMaximum = vm.Spectra.Bins[30].FrequencyHz.ToString("R", CultureInfo.InvariantCulture);
        Assert.True(vm.CanExport); Assert.True(vm.ValidateExportSelection()); vm.DisposeSignals();
    }
    [Fact]
    public async Task RecordedSignalH1UsesFullSpectrumAndChecksOnlyTheExportedBand()
    {
        var input = new SignalTransferInput(SignalTransferFixture.Spectrum(), 70, 170);
        var item = new Measurement(MeasurementDefinition.Unspecified(), new(input.Response, view: new(70, 170, CurveKind.Magnitude), signalTransfer: input));
        var path = Path.Combine(directory, "recorded-h1.mtproj");
        await new ProjectStore().SaveFileAsync(path, new([item], item.Definition.Id));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(path));
        vm.SelectedExportSource = vm.ExportSources.Single(s => s.Kind == ExportSource.SignalH1);
        Assert.Equal("0", vm.ExportMinimum); Assert.Equal("512", vm.ExportMaximum); Assert.True(vm.CanExport);
        vm.SelectedExportFormat = vm.ExportFormats.Single(f => f.Kind == ExportFormat.Frf);
        Assert.False(vm.CanExport); Assert.Contains("缺口", vm.ExportSelectionError);
        Assert.False(await vm.ExportResultsAsync(Path.Combine(directory, "invalid.frf")));
        Assert.False(File.Exists(Path.Combine(directory, "invalid.frf")));
        vm.ExportMinimum = "80"; vm.ExportMaximum = "90";
        Assert.True(vm.CanExport); Assert.Empty(vm.ExportSelectionError); Assert.True(vm.ValidateExportSelection());
        Assert.True(await vm.ExportResultsAsync(Path.Combine(directory, "valid.frf")), vm.ErrorMessage);
        vm.ExportMinimum = "0"; vm.SelectedExportFormat = vm.ExportFormats.Single(f => f.Kind == ExportFormat.Csv);
        Assert.True(vm.CanExport); Assert.True(await vm.ExportResultsAsync(Path.Combine(directory, "gaps.csv")), vm.ErrorMessage);
        var rows = ExportCsv.Read(await File.ReadAllTextAsync(Path.Combine(directory, "gaps.csv")));
        Assert.Equal(91, rows.Count); Assert.Equal("", rows[0]["real"]);
        vm.DisposeSignals();
    }
    [Fact]
    public async Task InvalidRangeDoesNotLeakIntoAnotherSourceOrNewProject()
    {
        var path = Path.Combine(directory, "modal.mtproj");
        await new ProjectStore().SaveFileAsync(path, ModalFocusFixture.Single());
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(path));
        vm.ExportMinimum = "invalid"; Assert.False(vm.CanExport);
        vm.SelectedExportSource = vm.ExportSources.Single(s => s.Kind == ExportSource.AdvancedModes);
        Assert.True(vm.CanExport); Assert.Empty(vm.ExportSelectionError);
        Assert.Equal(ExportContent.DynamicsParameters, vm.SelectedExportContentKind);
        vm.SelectedExportSource = vm.ExportSources.Single(s => s.Kind == ExportSource.ImportedFrf);
        Assert.True(vm.CanExport); Assert.Empty(vm.ExportSelectionError);
        vm.ExportMinimum = "invalid"; vm.NewProject();
        Assert.False(vm.CanExport); Assert.Empty(vm.ExportSelectionError); Assert.False(vm.CanGenerateReport);
        vm.DisposeSignals();
    }
    public void Dispose() => Directory.Delete(directory, true);
}

public sealed partial class RealModalWorkflowTests
{
    [Theory][InlineData("complex")][InlineData("real")][InlineData("reconstruct")][InlineData("version")]
    public async Task RecalculationPreservesSingleCurveExportChoice(string operation)
    {
        var vm = await Prepare(); vm.AnalysisVersionName = "original"; Assert.True(vm.SaveSingleAnalysisVersion());
        Assert.True(vm.PrepareCurrentDynamicsExport()); vm.SelectedExportContentKind = ExportContent.DynamicsComparison;
        if (operation == "complex") await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        else if (operation == "real") await vm.FitRealModalAsync();
        else if (operation == "reconstruct") await vm.ReconstructAdvancedAsync();
        else { await vm.FitRealModalAsync(); vm.SelectedExportContentKind = ExportContent.DynamicsComparison; Assert.True(vm.LoadAnalysisVersion(), vm.ErrorMessage); }
        Assert.False(vm.HasError, vm.ErrorMessage); Assert.Equal(ExportContent.DynamicsComparison, vm.SelectedExportContentKind);
        Assert.True(await vm.ExportResultsAsync(PathOf("recalculated-curves.csv")), vm.ErrorMessage);
        Assert.Equal(vm.AdvancedModal!.CurrentSamples.Count, ExportCsv.Read(await File.ReadAllTextAsync(PathOf("recalculated-curves.csv"))).Count);
        Assert.True(vm.PrepareCurrentDynamicsExport()); Assert.Equal(ExportContent.DynamicsParameters, vm.SelectedExportContentKind);
        vm.DisposeSignals();
    }
}

public sealed partial class CommonSearchWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task RecalculationPreservesCommonCurveExportChoice(bool matrix)
    {
        var vm = await Open(matrix); Assert.True(vm.PrepareCommonExport()); vm.SelectedExportContentKind = ExportContent.CommonCurves;
        await Fit(vm, matrix); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Equal(ExportContent.CommonCurves, vm.SelectedExportContentKind);
        Assert.True(await vm.ExportResultsAsync(PathFor("recalculated-curves.csv")), vm.ErrorMessage);
        Assert.Equal(vm.CommonChannels.Sum(c => c.Samples.Count), ExportCsv.Read(await File.ReadAllTextAsync(PathFor("recalculated-curves.csv"))).Count);
        Assert.True(vm.PrepareCommonExport()); Assert.Equal(ExportContent.CommonParameters, vm.SelectedExportContentKind);
        vm.DisposeSignals();
    }
}
