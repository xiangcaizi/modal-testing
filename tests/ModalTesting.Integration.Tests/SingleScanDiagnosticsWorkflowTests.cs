using System.IO;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;
public sealed class SingleScanDiagnosticsWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("single-diagnostics-").FullName;
    private string PathName => Path.Combine(directory, "project.mtproj");
    private async Task<MainWindowViewModel> Prepare()
    {
        var m = NoisySharedFixture.Create(.001)[1]; await new ProjectStore().SaveFileAsync(PathName, new([m], m.Definition.Id));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(PathName), vm.ErrorMessage);
        vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced); vm.AdvancedHighOrder = "20"; await vm.RunAnalysisAsync();
        vm.SuggestAdvancedCommand.Execute(null); await vm.ReconstructAdvancedAsync(); Assert.False(vm.HasError, vm.ErrorMessage); return vm;
    }
    [Fact]
    public async Task SavingCannotSilentlyCaptureHiddenAdvancedResult()
    {
        var vm = await Prepare(); Assert.True(vm.SaveSingleAnalysisVersionCommand.CanExecute(null));
        vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Single);
        Assert.NotNull(vm.AdvancedModal); Assert.False(vm.SaveSingleAnalysisVersionCommand.CanExecute(null)); Assert.False(vm.SaveSingleAnalysisVersion()); Assert.Empty(vm.AnalysisVersions);
        Assert.Contains("当前显示的方法", vm.SingleVersionSaveTarget);
        vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced); vm.AnalysisMinimum = "30"; vm.AdvancedHighOrder = "24";
        Assert.Contains("20—400", vm.SingleVersionSaveTarget); Assert.Contains("4—20", vm.SingleVersionSaveTarget);
        Assert.True(vm.SaveSingleAnalysisVersion(), vm.ErrorMessage); Assert.Equal(20, vm.VersionA!.Single!.Options.MaximumOrder);
    }
    [Fact]
    public async Task ContinuationPreservesChecksCommittedModelsAndHistoricalVersions()
    {
        var vm = await Prepare(); vm.SingleNoiseConfirmed = true; await vm.RefineSingleAsync(SharedRefinementWeighting.H1OutputNoise);
        vm.SingleCandidateNoiseConfirmed = true; Assert.False(vm.ContinueSingleScanCommand.CanExecute(null)); await vm.ReviewSingleCandidatesAsync();
        Assert.True(vm.SaveSingleAnalysisVersion(), vm.ErrorMessage); var before = vm.AdvancedModal!; var old = vm.VersionA;
        vm.RealModalBoundRows[0].MinimumHz = "unfinished-real"; vm.ComplexBoundRows[0].MaximumHz = "unfinished-complex";
        vm.AdvancedCandidate = vm.AdvancedRows.Last(); var focus = vm.AdvancedCandidate!.Pole.Key;
        Assert.True(vm.PrepareCurrentDynamicsExport()); vm.SelectedExportContentKind = ModalTesting.Storage.Exports.ExportContent.DynamicsComparison;
        vm.AdvancedRows.First(r => !r.Included).Included = true; var manual = vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToArray();
        Assert.True(vm.ContinueSingleScanCommand.CanExecute(null)); await vm.ContinueSingleScanAsync(new(true)); Assert.Same(before, vm.AdvancedModal);
        vm.AnalysisMinimum = "30"; Assert.False(vm.ContinueSingleScanCommand.CanExecute(null)); await vm.ContinueSingleScanAsync(); Assert.Same(before, vm.AdvancedModal); vm.AnalysisMinimum = "20";
        await vm.ContinueSingleScanAsync(); Assert.False(vm.HasError, vm.ErrorMessage); Assert.Equal("22", vm.AdvancedHighOrder);
        Assert.False(vm.SingleScanPending); Assert.Equal(before.Selected, vm.AdvancedModal!.Selected); Assert.Equal(manual, vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key));
        Assert.Equal(JsonSerializer.Serialize(before.Refinement!.Data), JsonSerializer.Serialize(vm.AdvancedModal.Refinement!.Data));
        Assert.Equal("unfinished-real", vm.RealModalBoundRows[0].MinimumHz); Assert.Equal("unfinished-complex", vm.ComplexBoundRows[0].MaximumHz);
        Assert.Equal(focus, vm.AdvancedCandidate!.Pole.Key);
        Assert.Equal(ModalTesting.Storage.Exports.ExportContent.DynamicsComparison, vm.SelectedExportContentKind);
        Assert.Same(old, vm.VersionA); Assert.Equal(20, vm.VersionA!.Single!.Options.MaximumOrder);
        vm.AnalysisVersionName = "续扫"; Assert.True(vm.SaveSingleAnalysisVersion()); Assert.True(await vm.SaveProjectAsync(PathName)); Assert.True(await vm.OpenProjectAsync(PathName), vm.ErrorMessage);
        Assert.Equal(22, vm.AdvancedModal!.Options.MaximumOrder); Assert.Equal(2, vm.AnalysisVersions.Count); Assert.NotEmpty(vm.SingleDiagnosticRows);
        Assert.False(new ModalVersionComparison(vm.AnalysisVersions[0], vm.AnalysisVersions[1]).CandidateChangesAvailable);
    }
    [Fact]
    public async Task ChainDisplayKeepsAllEvidenceAndPlotSnapshotIsIndependent()
    {
        var vm = await Prepare(); Assert.True(vm.SaveSingleAnalysisVersion());
        vm.SingleCandidateNoiseConfirmed = true; await vm.ReviewSingleCandidatesAsync(); vm.AnalysisVersionName = "噪声"; Assert.True(vm.SaveSingleAnalysisVersion());
        Assert.True(vm.VersionDisplayRows.Count < vm.VersionCandidateRows.Count); var chain = vm.VersionDisplayRows.First();
        Assert.Contains("匹配链", chain.Detail); Assert.Contains("阶次候选变化", chain.Detail);
        vm.VersionDisplayAllOrders = true; Assert.Equal(vm.VersionCandidateRows.Count, vm.VersionDisplayRows.Count);
        vm.VersionChangesOnly = false; Assert.Equal(vm.VersionA!.Single!.Poles.Count, vm.VersionDisplayRows.Count);
        vm.VersionDisplayAllOrders = false; Assert.Equal(SingleScanDiagnostics.ChainRoots(vm.VersionA.Single).Values.Distinct().Count(), vm.VersionDisplayRows.Count);
        Assert.Contains("原重构", vm.VersionAOrigin); Assert.Contains("历史 B", vm.VersionBOrigin);
        var source = vm.VersionPlot!; var copy = vm.CreateVersionPlotSnapshot(); Assert.NotSame(copy, source);
        Assert.Equal(((LineSeries)source.Series[0]).Points, ((LineSeries)copy.Series[0]).Points);
        vm.VersionCurve = "相位"; Assert.Equal(((LineSeries)source.Series[0]).Points, ((LineSeries)copy.Series[0]).Points);
        ((LineSeries)copy.Series[0]).Points.Clear(); Assert.NotEmpty(((LineSeries)source.Series[0]).Points);
    }
    [Fact]
    public async Task Version30From054PreservesHistoryAndRequiresSaveAsForAdoptionFormat()
    {
        var vm = await Prepare(); Assert.True(vm.SaveSingleAnalysisVersion()); Assert.True(await vm.SaveProjectAsync(PathName));
        var json = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(PathName))!; json["applicationVersion"] = "0.54.0"; json["version"] = 30; RemoveCurrentResult(json);
        await File.WriteAllTextAsync(PathName, json.ToJsonString()); Assert.True(await vm.OpenProjectAsync(PathName), vm.ErrorMessage); Assert.True(vm.ProjectRequiresSaveAs);
        Assert.Single(vm.AnalysisVersions); Assert.False(vm.IsDirty); Assert.False(vm.VersionA!.Single!.RefinementAdopted);
    }
    public void Dispose() => Directory.Delete(directory, true);
    private static void RemoveCurrentResult(System.Text.Json.Nodes.JsonNode node)
    {
        if(node is System.Text.Json.Nodes.JsonObject obj) { obj.Remove("currentResult"); obj.Remove("singleAnalysis"); obj.Remove("commonMethod"); foreach(var child in obj.ToArray()) if(child.Value is not null) RemoveCurrentResult(child.Value); }
        else if(node is System.Text.Json.Nodes.JsonArray array) foreach(var child in array) if(child is not null) RemoveCurrentResult(child);
    }
}
