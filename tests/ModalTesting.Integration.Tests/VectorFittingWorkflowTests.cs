using System.IO;
using System.Numerics;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed class VectorFittingWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("vector-fitting-workflow-").FullName;
    private string ProjectPath => Path.Combine(directory, "vf.mtproj");
    private async Task<MainWindowViewModel> Prepare()
    {
        var input = new FrequencyResponse(Enumerable.Range(0, 1417).Select(i =>
        {
            var f = 23 + .125 * i;
            return new FrfSample(f, new Complex(1e-9, 0) + new FittedMode(27.25, .008, 1e-7).ResponseAt(f)
                + new FittedMode(29.75, .012, -.8e-7).ResponseAt(f) + new FittedMode(89, .015, 2e-8).ResponseAt(f));
        }), FrfUnit.MetresPerNewton, UnitOrigin.Derived, "VF workflow fixture");
        await new ProjectStore().SaveFileAsync(ProjectPath, new(input, null, null, new(23, 200, CurveKind.Magnitude), null));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced);
        vm.AdvancedIdentification = vm.ModalIdentificationMethods.Single(m => m.Method == ModalIdentificationMethod.VectorFitting);
        await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage); Assert.True(vm.HasAdvancedScan);
        return vm;
    }

    [Fact]
    public async Task MethodSelectionRefinementArchiveExportAndReopenUseTheActualAlgorithm()
    {
        var vm = await Prepare(); var scan = vm.AdvancedModal!;
        Assert.Contains("VF", vm.AdvancedSummary); Assert.Equal("VF 稳定图", vm.AdvancedStabilityName);
        foreach (var f in new[] { 27.25, 29.75, 89 })
            vm.AdvancedRows.Where(r => r.Pole.Consecutive >= 2).MinBy(r => Math.Abs(r.Pole.FrequencyHz - f))!.Included = true;
        await vm.ReconstructAdvancedAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.InRange(vm.AdvancedModal!.RelativeError!.Value, 0, .001);
        vm.AdvancedIdentification = vm.ModalIdentificationMethods[0];
        Assert.True(vm.SingleScanPending); Assert.False(vm.RefineSingleEqualCommand.CanExecute(null));
        Assert.Equal(ModalIdentificationMethod.VectorFitting, vm.AdvancedModal.Options.Method);
        vm.AdvancedIdentification = vm.ModalIdentificationMethods[1];
        Assert.False(vm.SingleScanPending);
        await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        Assert.True(vm.HasSingleRefinement, vm.ErrorMessage);
        Assert.True(vm.AdvancedModal.CanAdoptRefinement, vm.SingleAdoptionDetail);
        Assert.Contains("可采用", vm.SingleRefinementState); Assert.True(vm.SetSingleRefinementAdoption(true));
        Assert.Equal("已采用精修", vm.SingleRefinementState);
        vm.AnalysisVersionName = "VF 参数"; Assert.True(vm.SaveSingleAnalysisVersion());
        Assert.Contains("VF", vm.VersionA!.Method);
        vm.SelectedExportSource = vm.ExportSources.Single(s => s.Kind == ExportSource.AdvancedModes);
        vm.ShowExportDiagnostics = true;
        vm.SelectedExportContent = vm.ExportContents.Single(c => c.Kind == ExportContent.Stability);
        var csv = Path.Combine(directory, "scan.csv"); Assert.True(await vm.ExportResultsAsync(csv), vm.ErrorMessage);
        var rows = ExportCsv.Read(await File.ReadAllTextAsync(csv));
        Assert.All(rows, r => { Assert.Equal(AdvancedModalResult.VectorFittingAlgorithm, r["algorithm"]); Assert.Equal("", r["effective_rank"]); });
        Assert.Contains(rows, r => r["vf_iterations"] == "8");
        Assert.Contains(rows, r => r.ContainsKey("refinement_adopted"));
        Assert.True(await vm.SaveProjectAsync(ProjectPath), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        Assert.Equal(ModalIdentificationMethod.VectorFitting, vm.AdvancedIdentification.Method);
        Assert.True(vm.AdvancedModal!.RefinementAdopted); Assert.Equal(scan.Poles, vm.AdvancedModal.Poles);
        Assert.Equal(scan.Orders.Select(o => o.VectorFitting), vm.AdvancedModal.Orders.Select(o => o.VectorFitting));
        vm.AdvancedIdentification = vm.ModalIdentificationMethods[0];
        await vm.RunAnalysisAsync(new CancellationToken(true));
        Assert.Equal(ModalIdentificationMethod.VectorFitting, vm.AdvancedModal.Options.Method);
    }

    [Theory]
    [InlineData("algorithm")] [InlineData("diagnostics")] [InlineData("version")]
    public async Task InconsistentSavedMethodOrDiagnosticsAreRejected(string mutation)
    {
        var vm = await Prepare(); Assert.True(await vm.SaveProjectAsync(ProjectPath));
        var root = JsonNode.Parse(await File.ReadAllTextAsync(ProjectPath))!;
        var scan = root["measurements"]![0]!["advancedModal"]!;
        if (mutation == "algorithm") scan["algorithm"] = AdvancedModalResult.Algorithm;
        if (mutation == "diagnostics") scan["orders"]![0]!["vectorFitting"] = null;
        if (mutation == "version") root["version"] = 32;
        await File.WriteAllTextAsync(ProjectPath, root.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(() => new ProjectStore().ReadFileAsync(ProjectPath));
    }
    public void Dispose() => Directory.Delete(directory, true);
}
