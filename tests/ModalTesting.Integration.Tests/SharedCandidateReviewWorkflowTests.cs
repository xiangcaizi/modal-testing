using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;
public sealed class SharedCandidateReviewWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-candidate-review-").FullName;
    private string FilePath => Path.Combine(directory, "review.mtproj");
    private async Task<MainWindowViewModel> Prepare()
    {
        var items = NoisySharedFixture.Create(.01);
        await new ProjectStore().SaveFileAsync(FilePath, new(items, items[0].Definition.Id));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(FilePath), vm.ErrorMessage);
        vm.UseSharedAdvanced = true; vm.SharedReferenceConfirmed = true; vm.SharedHighOrder = "20";
        await vm.ScanSharedAdvancedAsync(); Assert.False(vm.HasError, vm.ErrorMessage); return vm;
    }
    [Fact]
    public async Task DraftAssessmentFilteringLocalCurvesExportAndReopenKeepTheirSources()
    {
        var vm = await Prepare(); var strict = vm.AdvancedSharedModal!;
        Assert.Empty(AdvancedModalIdentifier.SuggestShared(strict));
        var manual = vm.SharedAdvancedRows.First(r => r.Review?.Status == SharedCandidateStatus.NeedsReview); manual.Included = true;
        Assert.True(await vm.SaveProjectAsync(FilePath), vm.ErrorMessage);
        vm.SharedCandidateNoiseConfirmed = true;
        Assert.Same(strict, vm.AdvancedSharedModal); Assert.False(vm.IsDirty); Assert.Contains(CandidatePolicyNames.Overall, vm.SharedConsistencySummary);
        await vm.AssessSharedConsistencyAsync(new(true)); Assert.Same(strict, vm.AdvancedSharedModal); Assert.False(vm.IsDirty);
        await vm.AssessSharedConsistencyAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.True(vm.SharedAdvancedRows.Single(r => r.Pole.Key == manual.Pole.Key).Included);
        Assert.Equal(strict.Scan.Poles, vm.AdvancedSharedModal!.Scan.Poles);
        vm.SuggestSharedAdvancedCommand.Execute(null); var checkedKeys = vm.SharedAdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToArray(); Assert.NotEmpty(checkedKeys);
        vm.SharedCandidateFilter = "待复核";
        Assert.All(vm.FilteredSharedAdvancedRows, r => Assert.True(r.Included || ReferenceEquals(r, vm.SharedCandidate) || r.Review!.Status == SharedCandidateStatus.NeedsReview));
        Assert.All(checkedKeys, key => Assert.Contains(vm.FilteredSharedAdvancedRows, r => r.Pole.Key == key));
        Assert.Equal(checkedKeys, vm.SharedAdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key));
        vm.SelectPole(checkedKeys[0], true); Assert.Equal("待复核", vm.SharedCandidateFilter);
        Assert.Equal(checkedKeys[0], vm.SharedCandidate!.Pole.Key);
        Assert.Equal(2, vm.SharedCandidateChannels.Count);
        vm.SharedCandidateChannel = vm.SharedCandidateChannels[1]; Assert.Contains("P2", vm.SharedCandidateLocalPlot!.Title);
        var localInput = (LineSeries)vm.SharedCandidateLocalPlot.Series.Single(s => s.Title == "输入");
        var e = vm.SharedCandidate.Review!;
        var expected = vm.AdvancedSharedModal.Input.Channels[1].Samples.Where(s => s.FrequencyHz >= e.MinimumHz && s.FrequencyHz <= e.MaximumHz).ToArray();
        Assert.Equal(expected.Select(s => s.FrequencyHz), localInput.Points.Select(p => p.X));
        Assert.Equal(expected.Select(s => s.Magnitude), localInput.Points.Select(p => p.Y));
        Assert.Equal(5, vm.SharedCandidateLocalPlot.Series.Count);
        await vm.ReconstructSharedAdvancedAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        vm.AnalysisVersionName = "局部噪声推荐"; Assert.True(vm.SaveAnalysisVersion(), vm.ErrorMessage);
        Assert.Contains("已确认条件", vm.VersionASummary);
        vm.SharedCandidateNoiseConfirmed = false; // Draft must not change committed/exported evidence.
        foreach (var content in new[] { ExportContent.Stability, ExportContent.Parameters })
        {
            var path = Path.Combine(directory, content + ".csv"); Assert.True(await vm.ExportAnalysisVersionAsync(path, content), vm.ErrorMessage);
            var csv = await File.ReadAllTextAsync(path); Assert.Contains(SharedCandidateReview.Algorithm, csv);
            Assert.Contains("residual_to_noise_rms", csv); Assert.Contains("Recommended", csv); Assert.Contains("overall_quality_passed", csv);
        }
        Assert.True(await vm.SaveProjectAsync(FilePath), vm.ErrorMessage);
        var copy = new MainWindowViewModel(); Assert.True(await copy.OpenProjectAsync(FilePath), copy.ErrorMessage); Assert.False(copy.IsDirty);
        Assert.True(copy.SharedCandidateNoiseConfirmed);
        Assert.Equal(JsonSerializer.Serialize(vm.AdvancedSharedModal.Consistency!.Review!.Evidence), JsonSerializer.Serialize(copy.AdvancedSharedModal!.Consistency!.Review!.Evidence));
        Assert.True(copy.AnalysisVersions[0].Snapshot.AdvancedSharedModal!.Consistency!.Review!.Options.NoiseAssumptionsConfirmed);
    }
    [Fact]
    public async Task Version26RetainsItsLegacyRuleUntilExplicitlyReassessed()
    {
        var items = NoisySharedFixture.Create(.01); var scan = AdvancedModalIdentifier.ScanShared(new(items, new(20,400,4,20), true), consistencyOptions: new());
        await new ProjectStore().SaveFileAsync(FilePath, new(items,items[0].Definition.Id,advancedSharedModal:scan));
        var json = JsonNode.Parse(await File.ReadAllTextAsync(FilePath))!; json["version"] = 26; json["advancedSharedModal"]!.AsObject().Remove("currentResult"); await File.WriteAllTextAsync(FilePath,json.ToJsonString());
        var original = await File.ReadAllBytesAsync(FilePath);
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(FilePath),vm.ErrorMessage);
        Assert.Null(vm.AdvancedSharedModal!.Consistency!.Review); Assert.Contains("旧规则",vm.SharedConsistencySummary); Assert.True(vm.ProjectRequiresSaveAs);
        vm.SharedCandidateNoiseConfirmed = true; await vm.AssessSharedConsistencyAsync(); Assert.False(vm.HasError,vm.ErrorMessage);
        Assert.NotNull(vm.AdvancedSharedModal!.Consistency!.Review); Assert.Equal(original,await File.ReadAllBytesAsync(FilePath));
    }
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task UnknownReviewAlgorithmAndDowngradedActiveOrNamedVersionsAreRejected(bool named, bool unknownAlgorithm)
    {
        var vm = await Prepare();
        if(named) { vm.AnalysisVersionName="候选"; Assert.True(vm.SaveAnalysisVersion()); vm.ClearSharedAdvancedCommand.Execute(null); }
        Assert.True(await vm.SaveProjectAsync(FilePath),vm.ErrorMessage);
        var json = JsonNode.Parse(await File.ReadAllTextAsync(FilePath))!;
        if(unknownAlgorithm) json["advancedSharedModal"]!["consistency"]!["options"]!["review"]!["algorithm"]="unknown";
        else json["version"]=26;
        await File.WriteAllTextAsync(FilePath,json.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(()=>new ProjectStore().ReadFileAsync(FilePath));
    }
    [Theory]
    [InlineData("algorithm")]
    [InlineData("noiseAssumptionsConfirmed")]
    public async Task ReviewPolicyMustNotBeInferredFromMissingFields(string field)
    {
        var vm=await Prepare();Assert.True(await vm.SaveProjectAsync(FilePath),vm.ErrorMessage);
        var json=JsonNode.Parse(await File.ReadAllTextAsync(FilePath))!;
        json["advancedSharedModal"]!["consistency"]!["options"]!["review"]!.AsObject().Remove(field);
        await File.WriteAllTextAsync(FilePath,json.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(()=>new ProjectStore().ReadFileAsync(FilePath));
    }
    public void Dispose() => Directory.Delete(directory,true);
}
