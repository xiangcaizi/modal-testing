using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;
public sealed class SingleRefinementWorkflowTests : IDisposable
{
    private readonly string directory=Directory.CreateTempSubdirectory("single-refinement-").FullName;
    private string ProjectPath=>Path.Combine(directory,"single.mtproj");
    private async Task<MainWindowViewModel> Prepare()
    {
        var m=NoisySharedFixture.Create(.001)[1]; await new ProjectStore().SaveFileAsync(ProjectPath,new([m],m.Definition.Id));
        var vm=new MainWindowViewModel();Assert.True(await vm.OpenProjectAsync(ProjectPath),vm.ErrorMessage);
        vm.AnalysisMethod=vm.AnalysisMethods.Single(m=>m.Kind==AnalysisFitKind.Advanced);vm.AdvancedHighOrder="20";
        await vm.RunAnalysisAsync();vm.SuggestAdvancedCommand.Execute(null);await vm.ReconstructAdvancedAsync();Assert.False(vm.HasError,vm.ErrorMessage);
        return vm;
    }
    [Fact]
    public async Task RefineSaveSwitchReopenAndExportStayWithTheCorrectResponse()
    {
        var vm=await Prepare();var original=vm.AdvancedModal!;vm.SingleNoiseConfirmed=true;
        Assert.True(vm.RefineSingleNoiseCommand.CanExecute(null));await vm.RefineSingleAsync(SharedRefinementWeighting.H1OutputNoise);Assert.False(vm.HasError,vm.ErrorMessage);
        var result=vm.AdvancedModal!;Assert.NotNull(result.Refinement);
        vm.ExportAnalysisCommand.Execute(null);Assert.Equal(ExportContent.DynamicsParameters,vm.SelectedExportContent.Kind);Assert.Equal(original.Samples,result.Samples);Assert.True(vm.HasSingleRefinement);
        vm.ShowSingleRefinementComparison=true;
        var curve=Assert.IsAssignableFrom<LineSeries>(vm.AnalysisResultPlot!.Series.Single(s=>s.Title=="复数精修"));Assert.Equal(result.Refinement.Samples[0].Select(s=>s.Magnitude),curve.Points.Select(p=>p.Y));
        vm.ExportSingleRefinementCommand.Execute(null);Assert.Equal(DynamicsResultSelection.Refinement,vm.SelectedDynamicsResult.Kind);
        vm.ShowExportDiagnostics=true;vm.SelectedExportContent=vm.ExportContents.Single(c=>c.Kind==ExportContent.RefinementParameters);
        var exportPath=Path.Combine(directory,"parameters.csv");Assert.True(await vm.ExportResultsAsync(exportPath),vm.ErrorMessage);
        var rows=ExportCsv.Read(await File.ReadAllTextAsync(exportPath));Assert.Equal(result.Selected.Count,rows.Count);
        Assert.All(rows,r=>{Assert.Equal(SharedModalRefinement.SingleBoundedAlgorithm,r["algorithm"]);Assert.Equal("1",r["review_required_responses"]);Assert.Equal("same-data-not-independent-validation",r["review_scope"]);});
        Assert.Equal(result.Refinement.Review.Poles[0].Channels[0].AfterResidualToNoise!.Value,rows[0].Number("review_after_residual_to_noise"));
        vm.SelectedExportContent=vm.ExportContents.Single(c=>c.Kind==ExportContent.RefinementComparison);
        Assert.True(await vm.ExportResultsAsync(Path.Combine(directory,"curves.csv")),vm.ErrorMessage);
        Assert.True(await vm.SaveProjectAsync(ProjectPath),vm.ErrorMessage);var stored=JsonSerializer.Serialize(result.Refinement.Review.Poles);
        var id=vm.SelectedMeasurement!.Id;Assert.True(vm.AddMeasurement());Assert.Null(vm.AdvancedModal);vm.SelectedMeasurement=vm.Measurements.Single(m=>m.Id==id);Assert.True(vm.HasSingleRefinement);
        Assert.True(await vm.OpenProjectAsync(ProjectPath),vm.ErrorMessage);Assert.False(vm.IsDirty);Assert.Equal(stored,JsonSerializer.Serialize(vm.AdvancedModal!.Refinement!.Review.Poles));
        Assert.Equal(ProjectStore.FormatVersion,JsonNode.Parse(await File.ReadAllTextAsync(ProjectPath))!["version"]!.GetValue<int>());
        vm.ClearSingleRefinementCommand.Execute(null);Assert.Null(vm.AdvancedModal.Refinement);Assert.Equal(original.Samples,vm.AdvancedModal.Samples);Assert.Empty(vm.SingleReviewRows);
    }
    [Fact]
    public async Task PendingSelectionSettingsCancellationAndFailureDoNotReplaceCommittedResults()
    {
        var vm=await Prepare();vm.SingleNoiseConfirmed=true;await vm.RefineSingleAsync(SharedRefinementWeighting.H1OutputNoise);var saved=vm.AdvancedModal!;
        var row=vm.AdvancedRows.First(r=>r.Included);row.Included=false;Assert.True(vm.SingleSelectionPending);Assert.False(vm.RefineSingleEqualCommand.CanExecute(null));Assert.Contains("选择有修改",vm.SingleWorkflowStatus);
        await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);Assert.Same(saved,vm.AdvancedModal);row.Included=true;
        vm.AdvancedHighOrder="22";Assert.True(vm.SingleScanPending);Assert.False(vm.RefineSingleEqualCommand.CanExecute(null));vm.AdvancedHighOrder="20";
        vm.AnalysisMinimum="25";Assert.True(vm.SingleScanPending);vm.AnalysisMinimum="20";Assert.False(vm.SingleScanPending);
        await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel,new(true));Assert.Same(saved,vm.AdvancedModal);
        vm.SingleNoiseConfirmed=false;await vm.RefineSingleAsync(SharedRefinementWeighting.H1OutputNoise);Assert.True(vm.HasError);Assert.Same(saved,vm.AdvancedModal);
        await vm.ReconstructAdvancedAsync();Assert.Null(vm.AdvancedModal!.Refinement);Assert.Empty(vm.SingleReviewRows);
    }
    [Theory]
    [InlineData("algorithm")] [InlineData("noiseSourceFingerprint")] [InlineData("version")]
    public async Task CorruptOrDowngradedRefinementDoesNotReplaceTheOpenProject(string field)
    {
        var vm=await Prepare();vm.SingleNoiseConfirmed=true;await vm.RefineSingleAsync(SharedRefinementWeighting.H1OutputNoise);Assert.True(await vm.SaveProjectAsync(ProjectPath),vm.ErrorMessage);
        var node=JsonNode.Parse(await File.ReadAllTextAsync(ProjectPath))!;
        if(field=="version")node["version"]=27;else node["measurements"]![0]!["advancedModal"]!["refinement"]![field]="invalid";
        var badPath=Path.Combine(directory,"bad.mtproj");await File.WriteAllTextAsync(badPath,node.ToJsonString());var before=vm.AdvancedModal;
        Assert.False(await vm.OpenProjectAsync(badPath));Assert.Same(before,vm.AdvancedModal);
    }
    [Fact]
    public async Task Version27WithoutSingleRefinementOpensAndRequiresSaveAs()
    {
        var vm=await Prepare();Assert.True(await vm.SaveProjectAsync(ProjectPath),vm.ErrorMessage);
        var node=JsonNode.Parse(await File.ReadAllTextAsync(ProjectPath))!;node["version"]=27; RemoveCurrentResult(node);node["measurements"]![0]!["advancedModal"]!.AsObject().Remove("candidateReview");
        await File.WriteAllTextAsync(ProjectPath,node.ToJsonString());var original=await File.ReadAllBytesAsync(ProjectPath);
        Assert.True(await vm.OpenProjectAsync(ProjectPath),vm.ErrorMessage);Assert.True(vm.ProjectRequiresSaveAs);
        Assert.True(vm.HasAdvancedReconstruction);Assert.Null(vm.AdvancedModal!.Refinement);
        Assert.True(await vm.SaveProjectAsync(Path.Combine(directory,"upgraded.mtproj")),vm.ErrorMessage);
        Assert.Equal(original,await File.ReadAllBytesAsync(ProjectPath));
    }
    public void Dispose()=>Directory.Delete(directory,true);
    private static void RemoveCurrentResult(System.Text.Json.Nodes.JsonNode node)
    {
        if(node is System.Text.Json.Nodes.JsonObject obj) { obj.Remove("currentResult"); obj.Remove("singleAnalysis"); obj.Remove("commonMethod"); foreach(var child in obj.ToArray()) if(child.Value is not null) RemoveCurrentResult(child.Value); }
        else if(node is System.Text.Json.Nodes.JsonArray array) foreach(var child in array) if(child is not null) RemoveCurrentResult(child);
    }
}
