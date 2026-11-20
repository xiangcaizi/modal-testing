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
public sealed class RefinementReviewWorkflowTests : IDisposable
{
    private readonly string directory=Directory.CreateTempSubdirectory("refinement-review-").FullName;
    private string PathName=>Path.Combine(directory,"review.mtproj");
    private async Task<MainWindowViewModel> Prepare()
    {
        var items=NoisySharedFixture.Create();await new ProjectStore().SaveFileAsync(PathName,new(items,items[0].Definition.Id));
        var vm=new MainWindowViewModel();Assert.True(await vm.OpenProjectAsync(PathName),vm.ErrorMessage);
        vm.UseSharedAdvanced=true;vm.SharedReferenceConfirmed=true;vm.SharedHighOrder="20";
        await vm.ScanSharedAdvancedAsync();Assert.False(vm.HasError,vm.ErrorMessage);return vm;
    }
    [Fact]
    public async Task CollapsedChainsPreserveExplicitSelectionAndHiddenPoleNavigation()
    {
        var vm=await Prepare();Assert.False(vm.SharedCandidateAllOrders);Assert.True(vm.FilteredSharedAdvancedRows.Count<vm.SharedAdvancedRows.Count);
        Assert.Equal(vm.SharedAdvancedRows.Select(r=>r.ChainKey).Distinct().Count(),vm.FilteredSharedAdvancedRows.Count);
        vm.SuggestSharedAdvancedCommand.Execute(null);var keys=vm.SharedAdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key).ToArray();Assert.Equal(4,keys.Length);
        var hidden=vm.SharedAdvancedRows.First(r=>!vm.FilteredSharedAdvancedRows.Contains(r));
        vm.SelectPole(hidden.Pole.Key,true);Assert.True(vm.SharedCandidateAllOrders);Assert.Same(hidden,vm.SharedCandidate);
        vm.SharedCandidateAllOrders=false;Assert.Contains(hidden,vm.FilteredSharedAdvancedRows);
        Assert.All(vm.SharedAdvancedRows.Where(r=>r.Included),r=>Assert.Contains(r,vm.FilteredSharedAdvancedRows));
        vm.SharedCandidateFilter="待复核";Assert.Equal(keys,vm.SharedAdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key));
        vm.SharedCandidateFilter="全部";await vm.ReconstructSharedAdvancedAsync();Assert.False(vm.HasError,vm.ErrorMessage);Assert.Equal(4,vm.AdvancedSharedModal!.Scan.Selected.Count);
    }
    [Fact]
    public async Task ReviewCurvesExportsAndNamedSnapshotsUseCommittedRefinement()
    {
        var vm=await Prepare();vm.SuggestSharedAdvancedCommand.Execute(null);await vm.ReconstructSharedAdvancedAsync();
        var original=vm.AdvancedSharedModal!.Consistency;vm.SharedNoiseAssumptionsConfirmed=true;await vm.RefineSharedAsync(SharedRefinementWeighting.H1OutputNoise);
        Assert.False(vm.HasError,vm.ErrorMessage);Assert.Same(original,vm.AdvancedSharedModal!.Consistency);Assert.True(vm.HasSharedRefinementReview);
        vm.SelectPole(vm.SharedAdvancedRows.First(r=>!r.Included).Pole.Key,true);Assert.False(vm.CanReviewCurrentSharedCandidate);
        vm.SelectPole(vm.SharedAdvancedRows.First(r=>r.Included).Pole.Key,true);Assert.True(vm.CanReviewCurrentSharedCandidate);
        vm.RefinementReviewPole=vm.RefinementReviewPoles.First(p=>p.Evidence.BeforeHz is >140 and <150);vm.RefinementReviewChannel=vm.RefinementReviewChannels[1];
        var p=vm.RefinementReviewPole.Evidence;var result=vm.AdvancedSharedModal;var points=((LineSeries)vm.RefinementReviewPlot!.Series.Single(s=>s.Title=="精修残差")).Points;
        var expected=result.Channels[1].Band.Select((s,k)=>(s.FrequencyHz,Value:(s.Value-result.Refinement!.Samples[1][k].Value).Magnitude)).Where(s=>s.FrequencyHz>=p.MinimumHz && s.FrequencyHz<=p.MaximumHz).ToArray();
        Assert.Equal(expected.Select(s=>s.Value),points.Select(s=>s.Y));Assert.Contains("同批数据",vm.RefinementReviewSummary);
        vm.AnalysisVersionName="精修复核";Assert.True(vm.SaveAnalysisVersion());
        var csvPath=Path.Combine(directory,"review.csv");Assert.True(await vm.ExportAnalysisVersionAsync(csvPath,ExportContent.RefinementParameters),vm.ErrorMessage);
        var csv=await File.ReadAllTextAsync(csvPath);Assert.Contains(SharedRefinementReview.Algorithm,csv);Assert.Contains("same-data-not-independent-validation",csv);
        Assert.Contains("review_after_residual_to_noise",csv);
        var exported=ExportCsv.Read(csv);Assert.Equal(8,exported.Count);
        var exportedChannel=exported.Single(r=>r["original_pole_key"]==p.PoleKey && r["measurement_id"]==result.Input.Channels[1].Definition.Id.ToString());
        Assert.Equal(p.Channels[1].AfterResidualToNoise!.Value,exportedChannel.Number("review_after_residual_to_noise"));
        Assert.Equal(p.MinimumHz,exportedChannel.Number("review_minimum_hz"));
        Assert.True(await vm.SaveProjectAsync(PathName),vm.ErrorMessage);
        var json=JsonNode.Parse(await File.ReadAllTextAsync(PathName))!;Assert.Null(json["advancedSharedModal"]!["refinement"]!["review"]); // Derived, no format change.
        var saved=JsonSerializer.Serialize(result.Refinement!.Review.Poles);
        Assert.True(await vm.OpenProjectAsync(PathName),vm.ErrorMessage);Assert.False(vm.IsDirty);
        Assert.Equal(saved,JsonSerializer.Serialize(vm.AdvancedSharedModal!.Refinement!.Review.Poles));
        Assert.Equal(saved,JsonSerializer.Serialize(vm.AnalysisVersions[0].Snapshot.AdvancedSharedModal!.Refinement!.Review.Poles));
        vm.ClearSharedRefinementCommand.Execute(null);Assert.False(vm.HasSharedRefinementReview);Assert.Empty(vm.RefinementReviewPoles);Assert.Null(vm.RefinementReviewPlot);
        Assert.NotNull(vm.AnalysisVersions[0].Snapshot.AdvancedSharedModal!.Refinement);
    }
    public void Dispose()=>Directory.Delete(directory,true);
}
