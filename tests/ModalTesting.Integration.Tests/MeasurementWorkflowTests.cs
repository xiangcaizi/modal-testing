using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed class MeasurementWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("multi-point-workflow-").FullName;
    private string PathFor(string name) => Path.Combine(directory, name);
    [Fact]
    public async Task FivePointsImportFitSwitchSaveReopenAndExportWithoutMixingIdentityOrSign()
    {
        var vm = new MainWindowViewModel(); var ids = new List<Guid>();
        for (var point = 0; point < 5; point++)
        {
            var path = await MultiPointFixture.WriteAsync(directory, point); await vm.ImportAsync(path, _ => null);
            Assert.False(vm.HasError, vm.ErrorMessage); Assert.Equal(point + 1, vm.Measurements.Count);
            var id = vm.CurrentMeasurement!.Id; ids.Add(id);
            var d = MultiPointFixture.Definition(point, id);
            vm.MeasurementSetup.Name = d.Name; vm.MeasurementSetup.ResponsePoint = d.Response.Code;
            vm.MeasurementSetup.ResponseDirection = d.Response.Direction;
            vm.MeasurementSetup.ResponseX = ((point + 1) * .2).ToString("G17", System.Globalization.CultureInfo.InvariantCulture);
            vm.MeasurementSetup.ResponseY = "0"; vm.MeasurementSetup.ResponseZ = "0";
            vm.MeasurementSetup.ExcitationPoint = "F1"; vm.MeasurementSetup.ExcitationDirection = MeasurementDirection.PositiveZ;
            Assert.True(vm.ApplyMeasurement(), vm.ErrorMessage);
            if (point == 0)
            {
                vm.AnalysisMinimum = "100"; vm.AnalysisMaximum = "140"; await vm.RunAnalysisAsync();
                Assert.False(vm.HasError, vm.ErrorMessage); Assert.NotNull(vm.FitResult);
            }
            vm.AnalysisMethod = vm.AnalysisMethods[1]; vm.AnalysisMinimum = "95"; vm.AnalysisMaximum = "205"; vm.AnalysisSeeds = "120, 175";
            await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
            for (var mode = 0; mode < 2; mode++)
            {
                var fitted = vm.MultiMode!.Fit.Modes[mode]; var expected = MultiPointFixture.Compliance(point, mode);
                Assert.InRange(fitted.FrequencyHz, (mode == 0 ? 120 : 175) - .001, (mode == 0 ? 120 : 175) + .001);
                Assert.InRange(Math.Abs(fitted.StaticCompliance / expected - 1), 0, 1e-4);
            }
            File.Delete(path); // Saved snapshots must not depend on external FRFs.
        }
        var snapshot = vm.CaptureProject();
        Assert.Equal(ids, snapshot.Measurements.Select(m => m.Definition.Id));
        var selected = vm.Measurements[2]; vm.SelectedMeasurement = selected;
        Assert.True(await vm.SaveProjectAsync(PathFor("collection.mtproj")), vm.ErrorMessage);
        var copy = new MainWindowViewModel(); Assert.True(await copy.OpenProjectAsync(PathFor("collection.mtproj")), copy.ErrorMessage);
        Assert.Equal(selected.Id, copy.CurrentMeasurement!.Id); Assert.False(copy.IsDirty);
        foreach (var point in new[] { 4, 0, 2, 1, 3 })
        {
            copy.SelectedMeasurement = copy.Measurements.Single(m => m.Id == ids[point]);
            Assert.Equal($"P{point + 1}", copy.CurrentMeasurement!.Response.Code); Assert.Equal(2, copy.AnalysisRows.Count);
            Assert.Equal(snapshot.Measurements[point].Data.MultiMode!.Fit.Modes, copy.MultiMode!.Fit.Modes);
            copy.ExportAnalysisCommand.Execute(null);
            Assert.True(await copy.ExportResultsAsync(PathFor($"point-{point}.csv")), copy.ErrorMessage);
            var rows = ExportCsv.Read(await File.ReadAllTextAsync(PathFor($"point-{point}.csv")));
            Assert.All(rows, row => { Assert.Equal(ids[point].ToString(), row["measurement_id"]); Assert.Equal($"P{point + 1}", row["response_point"]); Assert.Equal("F1", row["excitation_point"]); });
            Assert.Equal(point == 2 ? "NegativeZ" : "PositiveZ", rows[0]["response_direction"]);
            Assert.InRange(Math.Abs(rows[0].Number("static_compliance_m_per_n") / MultiPointFixture.Compliance(point, 0) - 1), 0, 1e-4);
        }
        copy.SelectedMeasurement = copy.Measurements[0]; copy.ClearAnalysisCommand.Execute(null);
        Assert.Null(copy.MultiMode); copy.SelectedMeasurement = copy.Measurements[1]; Assert.NotNull(copy.MultiMode);
        Assert.NotNull(snapshot.Measurements[0].Data.MultiMode); // An earlier snapshot is immutable.
        copy.SelectedMeasurement = copy.Measurements[0]; copy.AnalysisMethod = copy.AnalysisMethods[0];
        Assert.NotNull(copy.FitResult); Assert.Single(copy.AnalysisRows);
    }

    [Fact]
    public async Task AcquisitionSpectraAndSingleFitsStayWithTheirMeasurementAndDraftsDoNotLeak()
    {
        var vm = new MainWindowViewModel(); var first = vm.CurrentMeasurement!.Id;
        await vm.CaptureFixtureAsync(false); vm.AcceptImpactCommand.Execute(null); await vm.ComputeSpectraAsync();
        vm.OpenSpectralAnalysisCommand.Execute(null); await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        var record = vm.SelectedImpact!.Entry.Record; var fit = vm.SpectralFit; var spectrum = vm.Spectra;
        vm.AnalysisMinimum = "111"; vm.Setup.ResponsePoint = "draft P1"; vm.MeasurementSetup.Name = "unapplied name";
        Assert.True(vm.AddMeasurement()); Assert.Empty(vm.ImpactRows); Assert.Null(vm.SpectralFit); Assert.Null(vm.Spectra);
        var second = vm.CurrentMeasurement!.Id;
        vm.Setup.ResponsePoint = "P2"; await vm.CaptureFixtureAsync(false); vm.AcceptImpactCommand.Execute(null); await vm.ComputeSpectraAsync();
        var secondSpectrum = vm.Spectra;
        vm.SelectedMeasurement = vm.Measurements.Single(m => m.Id == first);
        Assert.Same(record, vm.SelectedImpact!.Entry.Record); Assert.Same(spectrum, vm.Spectra); Assert.Same(fit, vm.SpectralFit);
        Assert.Equal("111", vm.AnalysisMinimum); Assert.Equal("draft P1", vm.Setup.ResponsePoint); Assert.Equal("unapplied name", vm.MeasurementSetup.Name);
        vm.ResetImpactReviewCommand.Execute(null); Assert.Null(vm.Spectra); Assert.Null(vm.SpectralFit);
        vm.SelectedMeasurement = vm.Measurements.Single(m => m.Id == second); Assert.Same(secondSpectrum, vm.Spectra);
        Assert.True(await vm.SaveProjectAsync(PathFor("impact.mtproj")), vm.ErrorMessage);
        var restored = await new ProjectStore().ReadFileAsync(PathFor("impact.mtproj"));
        Assert.Null(restored.Measurements[0].Data.Spectra); Assert.NotNull(restored.Measurements[1].Data.Spectra);
        Assert.Equal("测量 1", restored.Measurements[0].Definition.Name); // Unapplied metadata is a draft.
    }

    [Fact]
    public async Task FailedImportAndBusyActionsKeepSelectionCollectionAndSavedState()
    {
        var vm = new MainWindowViewModel(); var path = await MultiPointFixture.WriteAsync(directory, 0);
        await vm.ImportAsync(path, _ => null); Assert.True(vm.AddMeasurement()); var second = vm.CurrentMeasurement!.Id;
        vm.SelectedMeasurement = vm.Measurements[0]; var first = vm.CurrentMeasurement!.Id; var data = vm.Data;
        Assert.True(await vm.SaveProjectAsync(PathFor("saved.mtproj")));
        await vm.ImportAsync(PathFor("missing.frf"), _ => null); Assert.Equal(2, vm.Measurements.Count); Assert.False(vm.IsDirty); Assert.Same(data, vm.Data);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel(); await vm.ImportAsync(path, _ => null, cancelled.Token);
        Assert.Equal(2, vm.Measurements.Count); Assert.False(vm.IsDirty);
        vm.AnalysisMethod = vm.AnalysisMethods[1]; vm.AnalysisSeeds = "120, 175";
        var running = vm.RunAnalysisAsync(); Assert.True(vm.IsBusy);
        Assert.False(vm.CanDeleteMeasurement);
        Assert.False(vm.DeleteCurrentMeasurement(_ => throw new InvalidOperationException("Busy deletion must not ask for confirmation.")));
        vm.SelectedMeasurement = vm.Measurements.Single(m => m.Id == second);
        Assert.False(vm.AddMeasurement()); Assert.False(vm.ApplyMeasurement()); Assert.Equal(first, vm.CurrentMeasurement!.Id);
        await running; Assert.False(vm.HasError, vm.ErrorMessage); Assert.NotNull(vm.MultiMode);
    }

    [Fact]
    public async Task InvalidMetadataKeepsCommittedDefinitionAndDataWhileNewProjectClearsAllItems()
    {
        var vm = new MainWindowViewModel(); await vm.ImportAsync(await MultiPointFixture.WriteAsync(directory, 0), _ => null);
        var old = vm.CurrentMeasurement; var data = vm.Data; Assert.True(await vm.SaveProjectAsync(PathFor("saved.mtproj")));
        vm.MeasurementSetup.ResponseX = "NaN"; vm.MeasurementSetup.ResponseY = "0"; vm.MeasurementSetup.ResponseZ = "0";
        Assert.False(vm.ApplyMeasurement()); Assert.Same(old, vm.CurrentMeasurement); Assert.Same(data, vm.Data); Assert.False(vm.IsDirty);
        Assert.True(vm.AddMeasurement()); vm.MeasurementSetup.Name = old!.Name; Assert.False(vm.ApplyMeasurement());
        vm.NewProject(); Assert.Single(vm.Measurements); Assert.Null(vm.Data); Assert.False(vm.IsDirty); Assert.Empty(vm.MeasurementSetup.ResponseX);
    }
    public void Dispose() { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
}
