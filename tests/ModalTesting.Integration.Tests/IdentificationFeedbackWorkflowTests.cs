using System.IO;
using ModalTesting.TestSupport;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
namespace ModalTesting.Integration.Tests;
public sealed partial class SharedModalWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task RestoringCommonBoundsNotifiesTheDisplayedRangeSummary(bool customResult)
    {
        var vm=await Open(result:true);var editor=vm.CreateLocalBoundsEditor(true)!;
        editor.Rows[0].MaximumDampingPercent="40";vm.ApplyLocalBounds(editor,true);
        if(customResult){await vm.FitSharedAsync();Assert.False(vm.HasError,vm.ErrorMessage);vm.ResetLocalBounds(true);}
        var visibleSummary=vm.SharedLocalBoundsSummary;
        vm.PropertyChanged+=(_,e)=>{if(e.PropertyName==nameof(vm.SharedLocalBoundsSummary))visibleSummary=vm.SharedLocalBoundsSummary;};
        Assert.True(vm.RestoreLocalFitSettings(true));Assert.Equal(customResult?"已自定义范围":"默认范围 · 可逐阶调整",vm.SharedLocalBoundsSummary);
        Assert.Equal(vm.SharedLocalBoundsSummary,visibleSummary);vm.DisposeSignals();
    }
}
public sealed partial class UnifiedAnalysisWorkflowTests
{
    [Theory][InlineData(false,false)][InlineData(false,true)][InlineData(true,false)][InlineData(true,true)]
    public async Task LocalInputFeedbackTracksBlockingBandAndPreservesExport(bool joint,bool spectral)
    {
        var item=SharedModalFixture.Create(modes:joint?2:1,spectral:spectral)[2];var vm=await Open(new([item],item.Definition.Id));
        vm.AnalysisMethod=vm.AnalysisMethods[joint?1:0];vm.AnalysisSource=vm.MultiSources[spectral?1:0];
        vm.AnalysisMinimum="95";vm.AnalysisMaximum=joint?"205":"145";vm.AnalysisSeeds="120,175";
        await vm.RunAnalysisAsync();Assert.False(vm.HasError,vm.ErrorMessage);Assert.Empty(vm.AnalysisInputFeedback);
        vm.ExportAnalysisCommand.Execute(null);Assert.True(await vm.ExportResultsAsync(Path.Combine(directory,"before.csv")),vm.ErrorMessage);
        var csv=await File.ReadAllTextAsync(Path.Combine(directory,"before.csv"));var result=vm.LocalAnalysisSnapshot;
        var changes=new List<string?>();vm.PropertyChanged+=(_,e)=>changes.Add(e.PropertyName);
        vm.AnalysisMinimum="bad";Assert.False(vm.CanRunAnalysis);Assert.False(vm.CanAutoAnalysis);
        Assert.True(vm.AnalysisInputFeedbackIsBlocking);Assert.Equal(vm.LocalAnalysisInputError,vm.AnalysisInputFeedback);
        Assert.Contains(nameof(vm.AnalysisInputFeedback),changes);Assert.Contains(nameof(vm.AnalysisInputFeedbackIsBlocking),changes);
        Assert.True(await vm.ExportResultsAsync(Path.Combine(directory,"invalid.csv")),vm.ErrorMessage);Assert.Equal(csv,await File.ReadAllTextAsync(Path.Combine(directory,"invalid.csv")));
        Assert.True(vm.RestoreLocalFitSettings(false));Assert.Empty(vm.AnalysisInputFeedback);Assert.False(vm.AnalysisInputFeedbackIsBlocking);Assert.Same(result,vm.LocalAnalysisSnapshot);
        Assert.True(await vm.SaveProjectAsync(ProjectPath),vm.ErrorMessage);Assert.True(await vm.OpenProjectAsync(ProjectPath),vm.ErrorMessage);
        Assert.Empty(vm.AnalysisInputFeedback);vm.ExportAnalysisCommand.Execute(null);
        Assert.True(await vm.ExportResultsAsync(Path.Combine(directory,"reopened.csv")),vm.ErrorMessage);Assert.Equal(csv,await File.ReadAllTextAsync(Path.Combine(directory,"reopened.csv")));vm.DisposeSignals();
    }
    [Theory][InlineData("")][InlineData("120,x")][InlineData("175,120")][InlineData("120")]
    public async Task OptionalManualSeedsDoNotBlockAutomaticRecommendation(string seeds)
    {
        var item=SharedModalFixture.Create()[0];var vm=await Open(new([item],item.Definition.Id));
        vm.AnalysisMethod=vm.AnalysisMethods[1];vm.AnalysisMinimum="95";vm.AnalysisMaximum="205";vm.AnalysisSeeds=seeds;
        Assert.False(vm.CanRunAnalysis);Assert.True(vm.CanAutoAnalysis);Assert.False(vm.AnalysisInputFeedbackIsBlocking);Assert.Contains("也可直接自动推荐",vm.AnalysisInputFeedback);
        vm.AnalysisMaximum="bad";Assert.True(vm.AnalysisInputFeedbackIsBlocking);Assert.False(vm.CanAutoAnalysis);
        vm.AnalysisMaximum="205";Assert.False(vm.AnalysisInputFeedbackIsBlocking);
        if(seeds.Length==0)
        {
            var pending=vm.RunAnalysisAsync(automatic:true);Assert.True(vm.IsBusy);Assert.False(vm.CanAutoAnalysis);
            Assert.False(vm.AnalysisInputFeedbackIsBlocking);await pending;Assert.False(vm.HasError,vm.ErrorMessage);Assert.Empty(vm.AnalysisInputFeedback);
        }
        vm.DisposeSignals();
    }
    [Fact]
    public async Task CustomRangeAutomaticAttemptExplainsTheActualConstraint()
    {
        var item=SharedModalFixture.Create()[0];var vm=await Open(new([item],item.Definition.Id));
        vm.AnalysisMethod=vm.AnalysisMethods[1];vm.AnalysisMinimum="95";vm.AnalysisMaximum="205";vm.AnalysisSeeds="120,175";
        var editor=vm.CreateLocalBoundsEditor(false)!;editor.Rows[0].MaximumDampingPercent="40";vm.ApplyLocalBounds(editor,false);
        await vm.RunAnalysisAsync(automatic:true);Assert.Contains("自定义参数范围",vm.ErrorMessage);Assert.Contains("使用初值拟合",vm.ErrorMessage);
        Assert.False(vm.CanAutoAnalysis);Assert.True(vm.CanRunAnalysis);vm.DisposeSignals();
    }
}
public sealed partial class RealModalWorkflowTests
{
    [Theory][InlineData(ModalIdentificationMethod.Lscf)][InlineData(ModalIdentificationMethod.VectorFitting)]
    public async Task InputFeedbackFollowsTheActiveIdentificationMethod(ModalIdentificationMethod method)
    {
        var vm=await Prepare();vm.AdvancedIdentification=vm.ModalIdentificationMethods.Single(m=>m.Method==method);
        vm.AdvancedCandidateMaximum="100";Assert.True(vm.AnalysisInputFeedbackIsBlocking);Assert.Equal(vm.SingleScanInputError,vm.AnalysisInputFeedback);
        vm.AnalysisMethod=vm.AnalysisMethods[0];Assert.Empty(vm.AnalysisInputFeedback);Assert.False(vm.AnalysisInputFeedbackIsBlocking);
        vm.AnalysisMethod=vm.AnalysisMethods[2];Assert.True(vm.AnalysisInputFeedbackIsBlocking);
        vm.AdvancedCandidateMaximum="40";Assert.Empty(vm.AnalysisInputFeedback);Assert.True(vm.CanRunAnalysis);vm.DisposeSignals();
    }
}
