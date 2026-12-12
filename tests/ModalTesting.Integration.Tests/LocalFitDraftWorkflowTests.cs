using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.TestSupport;
namespace ModalTesting.Integration.Tests;

public sealed partial class UnifiedAnalysisWorkflowTests
{
    [Theory][InlineData(false,false)][InlineData(true,false)][InlineData(false,true)][InlineData(true,true)]
    public async Task LocalDraftRecoveryPreservesResultAndExport(bool joint,bool spectral)
    {
        var item=SharedModalFixture.Create(modes:joint?2:1,spectral:spectral)[2];
        var vm=await Open(new([item],item.Definition.Id));
        vm.AnalysisSource=vm.MultiSources[spectral?1:0];vm.AnalysisMethod=vm.AnalysisMethods[joint?1:0];
        vm.AnalysisMinimum="95";vm.AnalysisMaximum=joint?"205":"145";vm.AnalysisSeeds="120,175";
        var bounds=vm.CreateLocalBoundsEditor(false)!;bounds.Rows[0].MaximumDampingPercent="40";vm.ApplyLocalBounds(bounds,false);
        await vm.RunAnalysisAsync();Assert.False(vm.HasError,vm.ErrorMessage);Assert.False(vm.LocalFitPending);
        var fit=vm.LocalAnalysisSnapshot;var plot=vm.AnalysisResultPlot;var originalLow=vm.AnalysisMinimum;
        vm.ExportAnalysisCommand.Execute(null);var path=Path.Combine(directory,"before.csv");
        Assert.True(await vm.ExportResultsAsync(path),vm.ErrorMessage);var csv=await File.ReadAllTextAsync(path);
        var notices=new List<string?>();vm.PropertyChanged+=(_,e)=>notices.Add(e.PropertyName);
        vm.AnalysisMinimum="bad";vm.ResetLocalBounds(false);if(joint)vm.AnalysisSeeds="invalid";
        Assert.True(vm.LocalFitPending);Assert.Contains("参数范围",vm.LocalFitNotice);Assert.Contains("拟合频段",vm.LocalFitNotice);
        Assert.Contains(nameof(vm.LocalFitNotice),notices);Assert.True(vm.RestoreLocalFitSettingsCommand.CanExecute(null));
        Assert.True(await vm.ExportResultsAsync(Path.Combine(directory,"pending.csv")),vm.ErrorMessage);
        Assert.Equal(csv,await File.ReadAllTextAsync(Path.Combine(directory,"pending.csv")));
        Assert.True(vm.RestoreLocalFitSettings(false));Assert.False(vm.LocalFitPending);Assert.Equal(originalLow,vm.AnalysisMinimum);
        Assert.Same(fit,vm.LocalAnalysisSnapshot);Assert.Same(plot,vm.AnalysisResultPlot);Assert.Equal("40",vm.CreateLocalBoundsEditor(false)!.Rows[0].MaximumDampingPercent);
        Assert.False(vm.RestoreLocalFitSettingsCommand.CanExecute(null));
        vm.AnalysisMinimum="100";
        Assert.True(await vm.SaveProjectAsync(ProjectPath),vm.ErrorMessage);Assert.True(await vm.OpenProjectAsync(ProjectPath),vm.ErrorMessage);
        Assert.False(vm.LocalFitPending);Assert.Equal(originalLow,vm.AnalysisMinimum);
        vm.ExportAnalysisCommand.Execute(null);Assert.True(await vm.ExportResultsAsync(Path.Combine(directory,"reopened.csv")),vm.ErrorMessage);
        Assert.Equal(csv,await File.ReadAllTextAsync(Path.Combine(directory,"reopened.csv")));vm.DisposeSignals();
    }

    [Fact]
    public async Task DefaultDialogApplyKeepsAutomaticRecommendationAvailable()
    {
        var item=SharedModalFixture.Create()[0];var vm=await Open(new([item],item.Definition.Id));
        vm.AnalysisMethod=vm.AnalysisMethods[1];vm.AnalysisMinimum="95";vm.AnalysisMaximum="205";vm.AnalysisSeeds="120,175";
        Assert.True(vm.CanAutoAnalysis);var editor=vm.CreateLocalBoundsEditor(false)!;
        vm.ApplyLocalBounds(editor,false);Assert.True(vm.CanAutoAnalysis);Assert.Null(editor.ReadOverride());
        editor.Rows[0].MaximumDampingPercent="40";vm.ApplyLocalBounds(editor,false);Assert.False(vm.CanAutoAnalysis);
        editor.Reset();vm.ApplyLocalBounds(editor,false);Assert.True(vm.CanAutoAnalysis);
        await vm.RunAnalysisAsync();Assert.False(vm.HasError,vm.ErrorMessage);Assert.Null(vm.CaptureProject().MultiMode!.Fit.SearchSettings);
        Assert.False(vm.LocalFitPending);vm.DisposeSignals();
    }

    [Theory][InlineData(2,3)][InlineData(3,2)]
    public void ChangedModeCountHasExplicitRecoveryWithoutDiscardingCustomBounds(int before,int after)
    {
        var oldSeeds=Enumerable.Range(1,before).Select(i=>40d*i).ToArray();var seeds=Enumerable.Range(1,after).Select(i=>40d*i).ToArray();
        var previous=new LocalModalBoundsModel(20,220,oldSeeds,null);previous.Rows[0].MaximumDampingPercent="40";
        var editor=new LocalModalBoundsModel(20,220,seeds,previous.Read());
        Assert.False(editor.CanApply);Assert.Equal(before,editor.Rows.Count);Assert.Equal("40",editor.Rows[0].MaximumDampingPercent);
        Assert.Contains("恢复默认范围",editor.Error);editor.Reset();Assert.True(editor.CanApply);Assert.Equal(after,editor.Rows.Count);Assert.Null(editor.ReadOverride());
    }
}
public sealed partial class SharedModalWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task CommonLocalRecoveryPreservesResultAndRequiresMeasurementConfirmation(bool spectral)
    {
        var vm=await Open(spectral,result:true);var result=vm.SharedModal;var plot=vm.SharedFitPlot;
        Assert.False(vm.SharedLocalFitPending);vm.PrepareSharedExport(ExportContent.Parameters);
        Assert.True(await vm.ExportResultsAsync(PathFor("before.csv")),vm.ErrorMessage);var csv=await File.ReadAllTextAsync(PathFor("before.csv"));
        var notifications=new List<string?>();vm.PropertyChanged+=(_,e)=>notifications.Add(e.PropertyName);
        vm.SharedSelections[0].IsSelected=false;vm.SharedMinimum="bad";vm.SharedSeeds="bad";
        Assert.True(vm.SharedLocalFitPending);Assert.Contains("频响输入",vm.SharedLocalFitNotice);Assert.Contains("初始频率",vm.SharedLocalFitNotice);
        Assert.Contains(nameof(vm.SharedLocalFitNotice),notifications);Assert.False(vm.SharedReferenceConfirmed);
        Assert.True(vm.RestoreLocalFitSettings(true));Assert.False(vm.SharedLocalFitPending);Assert.False(vm.SharedReferenceConfirmed);
        Assert.Same(result,vm.SharedModal);Assert.Same(plot,vm.SharedFitPlot);Assert.False(vm.FitSharedCommand.CanExecute(null));
        vm.SharedReferenceConfirmed=true;Assert.True(vm.FitSharedCommand.CanExecute(null));
        Assert.True(await vm.ExportResultsAsync(PathFor("after.csv")),vm.ErrorMessage);Assert.Equal(csv,await File.ReadAllTextAsync(PathFor("after.csv")));
        var editor=vm.CreateLocalBoundsEditor(true)!;editor.Rows[0].MaximumDampingPercent="40";vm.ApplyLocalBounds(editor,true);
        Assert.True(vm.SharedLocalFitPending);editor.Reset();vm.ApplyLocalBounds(editor,true);Assert.False(vm.SharedLocalFitPending);
        vm.SharedSeeds="100,180";Assert.True(vm.SharedLocalFitPending);
        Assert.True(await vm.SaveProjectAsync(PathFor("draft.mtproj")),vm.ErrorMessage);Assert.True(await vm.OpenProjectAsync(PathFor("draft.mtproj")),vm.ErrorMessage);
        Assert.False(vm.SharedLocalFitPending);vm.PrepareSharedExport(ExportContent.Parameters);
        Assert.True(await vm.ExportResultsAsync(PathFor("reopened.csv")),vm.ErrorMessage);Assert.Equal(csv,await File.ReadAllTextAsync(PathFor("reopened.csv")));vm.DisposeSignals();
    }
}
