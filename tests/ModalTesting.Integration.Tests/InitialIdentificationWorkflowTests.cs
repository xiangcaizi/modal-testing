using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModalTesting.Storage.Projects;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.TestSupport;
namespace ModalTesting.Integration.Tests;
public sealed partial class UnifiedAnalysisWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task InitialLocalBoundsValidatePersistAndExport(bool joint)
    {
        var item=SharedModalFixture.Create(modes:joint?2:1)[0];var vm=await Open(new([item],item.Definition.Id));
        vm.AnalysisMethod=vm.AnalysisMethods[joint?1:0];vm.AnalysisMinimum="95";vm.AnalysisMaximum=joint?"205":"145";vm.AnalysisSeeds="120,175";
        var editor=vm.CreateLocalBoundsEditor(false)!;Assert.NotNull(editor);
        editor.Rows[0].MaximumDampingPercent="100";Assert.False(editor.CanApply);Assert.Contains("第 1 阶",editor.Error);
        editor.Rows[0].MaximumDampingPercent="40";Assert.True(editor.CanApply);vm.ApplyLocalBounds(editor,false);
        Assert.False(vm.CanAutoAnalysis);await vm.RunAnalysisAsync();Assert.False(vm.HasError,vm.ErrorMessage);
        var settings=joint?vm.CaptureProject().MultiMode!.Fit.SearchSettings:vm.FitResult!.SearchSettings;
        Assert.Equal(.4,settings!.Bounds[0].MaximumDampingRatio);
        vm.ExportAnalysisCommand.Execute(null);var path=Path.Combine(directory,"bounds.csv");
        Assert.True(await vm.ExportResultsAsync(path),vm.ErrorMessage);var csv=await File.ReadAllTextAsync(path);Assert.Contains("initial_maximum_damping_percent",csv);
        Assert.True(await vm.SaveProjectAsync(ProjectPath),vm.ErrorMessage);Assert.True(await vm.OpenProjectAsync(ProjectPath),vm.ErrorMessage);
        Assert.Equal(JsonSerializer.Serialize(settings),JsonSerializer.Serialize(vm.CreateLocalBoundsEditor(false)!.Read()));
        vm.ExportAnalysisCommand.Execute(null);Assert.True(await vm.ExportResultsAsync(Path.Combine(directory,"reopened.csv")),vm.ErrorMessage);
        Assert.Equal(csv,await File.ReadAllTextAsync(Path.Combine(directory,"reopened.csv")));
        var saved=JsonNode.Parse(await File.ReadAllTextAsync(ProjectPath))!;saved["version"]=42;
        var legacy=Path.Combine(directory,"invalid-old-version.mtproj");await File.WriteAllTextAsync(legacy,saved.ToJsonString());
        Assert.Contains("43",(await Assert.ThrowsAsync<FormatException>(()=>new ProjectStore().ReadFileAsync(legacy))).Message);

        vm.AnalysisMaximum="110";Assert.False(vm.CanRunAnalysis);Assert.NotEmpty(vm.LocalAnalysisInputError);
        vm.DisposeSignals();
    }
}
public sealed partial class RealModalWorkflowTests
{
    [Theory][InlineData(ModalIdentificationMethod.Lscf)][InlineData(ModalIdentificationMethod.VectorFitting)]
    public async Task CandidateDampingRangeHasPendingRecoveryAndSavedScan(ModalIdentificationMethod method)
    {
        var vm=await Prepare();vm.AnalysisMethod=vm.AnalysisMethods.Single(m=>m.Kind==AnalysisFitKind.Advanced);
        vm.AdvancedIdentification=vm.ModalIdentificationMethods.Single(m=>m.Method==method);
        vm.AdvancedCandidateMaximum="100";Assert.False(vm.CanRunAnalysis);Assert.Contains("候选阻尼",vm.SingleScanInputError);
        Assert.True(vm.RestoreSingleScanSettings());Assert.Equal("20",vm.AdvancedCandidateMaximum);
        vm.AdvancedIdentification=vm.ModalIdentificationMethods.Single(m=>m.Method==method);vm.AdvancedCandidateMaximum="40";
        Assert.True(vm.CanRunAnalysis);await vm.ScanAdvancedAsync();Assert.False(vm.HasError,vm.ErrorMessage);
        Assert.Equal(.4,vm.AdvancedModal!.Options.EffectiveDampingRange.MaximumRatio);
        Assert.True(await vm.SaveProjectAsync(PathOf("range.mtproj")),vm.ErrorMessage);Assert.True(await vm.OpenProjectAsync(PathOf("range.mtproj")),vm.ErrorMessage);
        Assert.Equal("40",vm.AdvancedCandidateMaximum);Assert.Equal(method,vm.AdvancedModal!.Options.Method);
        var export=ResultExport.Prepare(vm.CaptureProject(),new(ExportSource.AdvancedModes,ExportContent.Stability,ExportFormat.Csv));
        Assert.Contains("candidate_maximum_damping_percent",export.Headers);vm.DisposeSignals();
    }
}
public sealed partial class CommonCurrentWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task CommonCandidateRangeInvalidAndPendingRecovery(bool matrix)
    {
        var vm=await Open(matrix);var before=vm.CommonCurrent;
        if(matrix)vm.PolyCandidateMaximum="100";else vm.SharedCandidateMaximum="100";
        Assert.False((matrix?vm.ScanPolyCommand:vm.ScanSharedAdvancedCommand).CanExecute(null));
        Assert.True(vm.CommonScanPending);Assert.True(vm.RestoreCommonScanSettings());
        Assert.Equal("20",matrix?vm.PolyCandidateMaximum:vm.SharedCandidateMaximum);
        Assert.Same(before,vm.CommonCurrent);Assert.True((matrix?vm.ScanPolyCommand:vm.ScanSharedAdvancedCommand).CanExecute(null));
        vm.DisposeSignals();
    }
}

public sealed partial class SharedModalWorkflowTests
{
    [Fact]
    public async Task LocalCommonBoundsRoundTripWithSameExport()
    {
        var vm=await Open(false,result:true);var editor=vm.CreateLocalBoundsEditor(true)!;
        Assert.NotNull(editor);editor.Rows[0].MaximumDampingPercent="40";vm.ApplyLocalBounds(editor,true);
        await vm.FitSharedAsync();Assert.False(vm.HasError,vm.ErrorMessage);
        Assert.Equal(.4,vm.SharedModal!.Input.SearchSettings!.Bounds[0].MaximumDampingRatio);
        vm.PrepareSharedExport(ExportContent.Parameters);Assert.True(await vm.ExportResultsAsync(PathFor("bounds.csv")),vm.ErrorMessage);
        var before=await File.ReadAllTextAsync(PathFor("bounds.csv"));Assert.Contains("initial_maximum_damping_percent",before);
        Assert.True(await vm.SaveProjectAsync(PathFor("bounds.mtproj")),vm.ErrorMessage);Assert.True(await vm.OpenProjectAsync(PathFor("bounds.mtproj")),vm.ErrorMessage);
        Assert.Equal("40",vm.CreateLocalBoundsEditor(true)!.Rows[0].MaximumDampingPercent);
        vm.PrepareSharedExport(ExportContent.Parameters);Assert.True(await vm.ExportResultsAsync(PathFor("reopened.csv")),vm.ErrorMessage);
        Assert.Equal(before,await File.ReadAllTextAsync(PathFor("reopened.csv")));vm.DisposeSignals();
    }
}
