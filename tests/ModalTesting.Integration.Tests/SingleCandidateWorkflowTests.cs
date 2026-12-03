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
public sealed class SingleCandidateWorkflowTests:IDisposable
{
    private readonly string directory=Directory.CreateTempSubdirectory("single-candidates-").FullName;
    private string FilePath=>Path.Combine(directory,"single.mtproj");
    private async Task<MainWindowViewModel> Prepare()
    {
        var m=NoisySharedFixture.Create(.001)[1];await new ProjectStore().SaveFileAsync(FilePath,new([m],m.Definition.Id));
        var vm=new MainWindowViewModel();Assert.True(await vm.OpenProjectAsync(FilePath),vm.ErrorMessage);
        vm.AnalysisMethod=vm.AnalysisMethods.Single(m=>m.Kind==AnalysisFitKind.Advanced);vm.AdvancedHighOrder="20";await vm.RunAnalysisAsync();Assert.False(vm.HasError,vm.ErrorMessage);return vm;
    }
    [Fact]
    public async Task DraftRulesCancellationAndReassessmentKeepManualSelectionReconstructionAndRefinement()
    {
        var vm=await Prepare();vm.SuggestAdvancedCommand.Execute(null);await vm.ReconstructAdvancedAsync();
        vm.SingleNoiseConfirmed=true;await vm.RefineSingleAsync(SharedRefinementWeighting.H1OutputNoise);Assert.False(vm.HasError,vm.ErrorMessage);
        var before=vm.AdvancedModal!;Assert.True(await vm.SaveProjectAsync(FilePath),vm.ErrorMessage);
        var manual=vm.AdvancedRows.First(r=>!r.Included);manual.Included=true;
        vm.AdvancedCandidate = manual;
        Assert.Contains("待重构选择：已勾选", vm.SingleCandidateSelectionState);
        Assert.Contains("已提交重构：未包含此候选", vm.SingleCandidateSelectionState);
        var adviceBeforeDraft = vm.SingleCandidateNextStep;
        var checkedKeys=vm.AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key).ToArray();
        vm.SingleCandidateNoiseConfirmed=true;Assert.True(vm.SingleCandidatePolicyPending);Assert.False(vm.IsDirty);
        Assert.Contains("待重新评估",vm.SingleCandidatePolicySummary);Assert.Same(before,vm.AdvancedModal);
        Assert.Contains(CandidatePolicyNames.Overall, vm.SingleCandidateOverview);
        Assert.Equal(adviceBeforeDraft, vm.SingleCandidateNextStep);
        await vm.ReviewSingleCandidatesAsync(new(true));Assert.Same(before,vm.AdvancedModal);Assert.False(vm.IsDirty);
        vm.AnalysisMinimum="25";Assert.False(vm.ReviewSingleCandidatesCommand.CanExecute(null));await vm.ReviewSingleCandidatesAsync();Assert.Same(before,vm.AdvancedModal);vm.AnalysisMinimum="20";
        await vm.ReviewSingleCandidatesAsync();Assert.False(vm.HasError,vm.ErrorMessage);Assert.False(vm.SingleCandidatePolicyPending);
        Assert.Contains(CandidatePolicyNames.Noise, vm.SingleCandidateOverview);
        Assert.Equal(checkedKeys,vm.AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key));
        Assert.Equal(before.Selected,vm.AdvancedModal!.Selected);Assert.Equal(before.Samples,vm.AdvancedModal.Samples);
        Assert.Equal(JsonSerializer.Serialize(before.Refinement!.Data),JsonSerializer.Serialize(vm.AdvancedModal.Refinement!.Data));
        Assert.True(await vm.SaveProjectAsync(FilePath),vm.ErrorMessage);var evidence=JsonSerializer.Serialize(vm.AdvancedModal.CandidateReview!.Evidence);
        vm.SingleCandidateNoiseConfirmed=false;Assert.True(vm.SingleCandidatePolicyPending);
        vm.SelectedExportSource=vm.ExportSources.Single(s=>s.Kind==ExportSource.AdvancedModes);
        vm.ShowExportDiagnostics=true;
        foreach(var content in new[]{ExportContent.Stability,ExportContent.Parameters})
        {
            vm.SelectedExportContent=vm.ExportContents.Single(c=>c.Kind==content);var path=Path.Combine(directory,content+".csv");Assert.True(await vm.ExportResultsAsync(path),vm.ErrorMessage);
            var rows=ExportCsv.Read(await File.ReadAllTextAsync(path));var row=rows.First(r=>r["candidate_status"]=="Recommended");
            Assert.Equal(SingleCandidateReview.Algorithm,row["candidate_review_algorithm"]);Assert.Equal("true",row["candidate_noise_confirmed"]);
            var e=vm.AdvancedModal.CandidateReview.Evidence.Single(e=>e.PoleKey==row["pole_key"]);
            Assert.Equal(e.Response!.ResidualToNoiseRatio!.Value,row.Number("candidate_residual_to_noise"));Assert.Equal(.05,row.Number("candidate_maximum_order_error"));
            Assert.Equal("single-response-same-data-no-cross-response-mac",row["candidate_scope"]);
        }
        Assert.True(await vm.OpenProjectAsync(FilePath),vm.ErrorMessage);Assert.False(vm.IsDirty);Assert.True(vm.SingleCandidateNoiseConfirmed);
        Assert.Equal(evidence,JsonSerializer.Serialize(vm.AdvancedModal!.CandidateReview!.Evidence));Assert.True(vm.HasSingleRefinement);
    }
    [Fact]
    public async Task ChainFoldingFilteringAndPlotSelectionKeepCheckboxesAndCorrectLocalCurves()
    {
        var vm=await Prepare();Assert.True(vm.FilteredSingleCandidateRows.Count<vm.AdvancedRows.Count);
        vm.SuggestAdvancedCommand.Execute(null);var checkedKeys=vm.AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key).ToArray();Assert.Equal(4,checkedKeys.Length);
        var plot=vm.AdvancedStabilityPlot;vm.SingleCandidateFilter="不推荐";
        Assert.All(checkedKeys,k=>Assert.Contains(vm.FilteredSingleCandidateRows,r=>r.Pole.Key==k));
        Assert.Equal(checkedKeys,vm.AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key));
        var hidden=vm.AdvancedRows.First(r=>!vm.FilteredSingleCandidateRows.Contains(r));vm.SelectPole(hidden.Pole.Key,false);
        Assert.Equal("全部",vm.SingleCandidateFilter);Assert.True(vm.SingleCandidateAllOrders);Assert.Same(hidden,vm.AdvancedCandidate);Assert.Same(plot,vm.AdvancedStabilityPlot);
        var reviewed=vm.AdvancedRows.First(r=>r.SingleReview?.Response is not null);vm.AdvancedCandidate=reviewed;
        var e=reviewed.SingleReview!;var line=(LineSeries)vm.SingleCandidateLocalPlot!.Series.Single(s=>s.Title=="实测频响");
        var samples=vm.AdvancedModal!.Band.Where(s=>s.FrequencyHz>=e.MinimumHz && s.FrequencyHz<=e.MaximumHz);
        Assert.Equal(samples.Select(s=>s.Magnitude),line.Points.Select(p=>p.Y));Assert.Equal(2,vm.SingleCandidateLocalPlot.Series.Count);Assert.Equal(2,vm.CandidateDiagnosticPlot!.Series.Count);
        vm.SingleCandidateAllOrders=false;Assert.Contains(reviewed,vm.FilteredSingleCandidateRows);Assert.Contains("跨响应 MAC",vm.SingleCandidateDetail);
    }
    [Fact]
    public async Task GraphToggleAndTableSelectionReplaceOnlyTheSameChainAndLeaveComputedResultUntouched()
    {
        var vm = await Prepare(); vm.SuggestAdvancedCommand.Execute(null); await vm.ReconstructAdvancedAsync();
        var result = vm.AdvancedModal!;
        var selected = vm.AdvancedRows.Where(r => r.Included).ToArray();
        var child = selected.First(r => r.Pole.PreviousIndex is not null);
        var parent = vm.AdvancedRows.Single(r => r.Pole.Key == $"{child.Pole.Order - 2}:{child.Pole.PreviousIndex}");
        vm.ToggleSinglePole(parent.Pole.Key);
        Assert.True(parent.Included); Assert.False(child.Included); Assert.Same(parent, vm.AdvancedCandidate);
        Assert.All(selected.Where(r => r != child), r => Assert.True(r.Included));
        Assert.True(vm.SingleSelectionPending); Assert.Same(result, vm.AdvancedModal);
        Assert.Equal(result.CurrentParameters, vm.CurrentModalParameters);
        vm.ToggleSinglePole(parent.Pole.Key); Assert.False(parent.Included);
        parent.Included = true; child.Included = true; Assert.False(parent.Included);
        Assert.Equal(selected.Select(r => r.Pole.Key), vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key));
        parent.Included = true;
        Assert.True(vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Order).Distinct().Count() > 1);
        await vm.ReconstructAdvancedAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Contains(vm.AdvancedModal!.Selected, r => r.PoleKey == parent.Pole.Key);
        Assert.DoesNotContain(vm.AdvancedModal.Selected, r => r.PoleKey == child.Pole.Key);
        Assert.Equal(4, vm.CurrentModalParameters.Count);
    }
    [Fact]
    public async Task CandidatePreviewSeparatesDiagnosticsAndUsesOnlyTheAppliedPolicy()
    {
        var vm = await Prepare(); vm.SuggestAdvancedCommand.Execute(null);
        vm.AdvancedCandidate = vm.AdvancedRows.First(r => r.Included);
        var before = vm.AdvancedModal; var keys = vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToArray();
        Assert.Equal(2, vm.SingleCandidateLocalPlot!.Series.Count);
        Assert.DoesNotContain(vm.CandidateChecks, r => r.Check.Contains("/ 噪声"));
        vm.SingleCandidateNoiseConfirmed = true;
        Assert.Contains(CandidatePolicyNames.Overall, vm.CandidateRule);
        Assert.DoesNotContain(vm.CandidateChecks, r => r.Check.Contains("/ 噪声"));
        vm.ShowCandidateComponent = true; Assert.Equal(3, vm.SingleCandidateLocalPlot!.Series.Count);
        vm.CandidateCurve = vm.Curves.Single(c => c.Kind == CurveKind.Phase);
        var line = (LineSeries)vm.SingleCandidateLocalPlot.Series[0]; var e = vm.AdvancedCandidate.SingleReview!;
        Assert.Equal(before!.Band.Where(s => s.FrequencyHz >= e.MinimumHz && s.FrequencyHz <= e.MaximumHz).Select(s => s.Value.Phase * 180 / Math.PI), line.Points.Select(p => p.Y));
        Assert.Same(before, vm.AdvancedModal); Assert.Equal(keys, vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key));
        await vm.ReviewSingleCandidatesAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Contains(CandidatePolicyNames.Noise, vm.CandidateRule);
        Assert.Equal(2, vm.CandidateChecks.Count(r => r.Check.Contains("/ 噪声")));
    }
    [Fact]
    public async Task Version28RetainsLegacySelectionUntilExplicitReviewAndRequiresSaveAs()
    {
        var vm=await Prepare();vm.SuggestAdvancedCommand.Execute(null);await vm.ReconstructAdvancedAsync();Assert.True(await vm.SaveProjectAsync(FilePath),vm.ErrorMessage);
        var node=JsonNode.Parse(await File.ReadAllTextAsync(FilePath))!;node["version"]=28; RemoveCurrentResult(node);node["measurements"]![0]!["advancedModal"]!.AsObject().Remove("candidateReview");
        await File.WriteAllTextAsync(FilePath,node.ToJsonString());var original=await File.ReadAllBytesAsync(FilePath);
        Assert.True(await vm.OpenProjectAsync(FilePath),vm.ErrorMessage);Assert.True(vm.ProjectRequiresSaveAs);Assert.Null(vm.AdvancedModal!.CandidateReview);
        var selection=vm.AdvancedModal.Selected.ToArray();Assert.Contains("旧扫描",vm.SingleCandidatePolicySummary);
        await vm.ReviewSingleCandidatesAsync();Assert.NotNull(vm.AdvancedModal.CandidateReview);Assert.Equal(selection,vm.AdvancedModal.Selected);
        Assert.True(await vm.SaveProjectAsync(Path.Combine(directory,"upgraded.mtproj")),vm.ErrorMessage);Assert.Equal(original,await File.ReadAllBytesAsync(FilePath));
    }
    [Theory]
    [InlineData("algorithm")] [InlineData("noiseSourceFingerprint")] [InlineData("version")] [InlineData("missingConfirmation")] [InlineData("estimates")]
    public async Task CorruptReviewIsRejectedWithoutReplacingOpenResult(string mutation)
    {
        var vm=await Prepare();Assert.True(await vm.SaveProjectAsync(FilePath),vm.ErrorMessage);var node=JsonNode.Parse(await File.ReadAllTextAsync(FilePath))!;
        var review=node["measurements"]![0]!["advancedModal"]!["candidateReview"]!;
        if(mutation=="version")node["version"]=28;
        else if(mutation=="algorithm")review["options"]!["algorithm"]="unknown";
        else if(mutation=="noiseSourceFingerprint")review[mutation]="invalid";
        else if(mutation=="estimates")review[mutation]!.AsArray().RemoveAt(0);
        else review["options"]!.AsObject().Remove("noiseAssumptionsConfirmed");
        var bad=Path.Combine(directory,"bad.mtproj");await File.WriteAllTextAsync(bad,node.ToJsonString());var before=vm.AdvancedModal;
        Assert.False(await vm.OpenProjectAsync(bad));Assert.Same(before,vm.AdvancedModal);
    }
    public void Dispose()=>Directory.Delete(directory,true);
    private static void RemoveCurrentResult(System.Text.Json.Nodes.JsonNode node)
    {
        if(node is System.Text.Json.Nodes.JsonObject obj) { obj.Remove("currentResult"); obj.Remove("singleAnalysis"); obj.Remove("commonMethod"); foreach(var child in obj.ToArray()) if(child.Value is not null) RemoveCurrentResult(child.Value); }
        else if(node is System.Text.Json.Nodes.JsonArray array) foreach(var child in array) if(child is not null) RemoveCurrentResult(child);
    }
}
