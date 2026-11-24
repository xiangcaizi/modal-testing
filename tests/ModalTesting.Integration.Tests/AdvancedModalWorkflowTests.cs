using System.IO;
using System.Numerics;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;

namespace ModalTesting.Integration.Tests;
public sealed class AdvancedModalWorkflowTests : IDisposable
{
    private readonly string directory=Directory.CreateTempSubdirectory("advanced-modal-").FullName;
    private string ProjectPath=>Path.Combine(directory,"advanced.mtproj");
    private static ModalProject Project()
    {
        var data=new FrequencyResponse(Enumerable.Range(0,1001).Select(i=>
        {
            var f=10+.49*i; var value=new[] {70d,145,152,240,335,420}.Select((frequency,j)=>new FittedMode(frequency,.008+.001*j,1e-7/(j+1)).ResponseAt(f)).Aggregate(new Complex(1e-9,0),(a,b)=>a+b);
            return new FrfSample(f,value);
        }),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"validation six modes");
        return new(data,null,null,new(10,500,CurveKind.Magnitude),null);
    }
    [Fact]
    public async Task NoRecommendedCandidatesDoesNotClaimTheSelectionIsReady()
    {
        await new ProjectStore().SaveFileAsync(ProjectPath, Project());
        var vm = new MainWindowViewModel();
        Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced);
        vm.AdvancedLowOrder = "4"; vm.AdvancedHighOrder = "8";
        vm.AdvancedFrequencyTolerance = "0.01"; vm.AdvancedDampingTolerance = "1";
        await vm.RunAnalysisAsync();
        Assert.True(vm.HasAdvancedScan, vm.ErrorMessage);
        Assert.Contains("未找到满足推荐条件", vm.SingleWorkflowStatus);
        Assert.Contains("未找到满足推荐条件", vm.StatusText);
        Assert.False(vm.ReconstructAdvancedCommand.CanExecute(null));
    }
    [Fact]
    public async Task ScanSelectReconstructArchiveAndExportPreservesComputedSource()
    {
        await new ProjectStore().SaveFileAsync(ProjectPath,Project()); var vm=new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(ProjectPath),vm.ErrorMessage);
        vm.AnalysisMethod=vm.AnalysisMethods.Single(m=>m.Kind==AnalysisFitKind.Advanced); await vm.RunAnalysisAsync();
        Assert.False(vm.HasError,vm.ErrorMessage); Assert.True(vm.HasAdvancedScan); Assert.False(vm.HasAdvancedReconstruction); Assert.Null(vm.MultiMode);
        vm.SuggestAdvancedCommand.Execute(null); Assert.True(vm.AdvancedRows.Count(r=>r.Included)>=6);
        await vm.ReconstructAdvancedAsync(); Assert.False(vm.HasError,vm.ErrorMessage); Assert.True(vm.HasAdvancedReconstruction);
        Assert.NotNull(vm.AnalysisResidualPlot); Assert.True(vm.AdvancedModal!.RelativeError < .02);
        var result=vm.AdvancedModal;
        vm.SelectPole(result.SelectedPoles.Last().Key,false);
        Assert.Equal(result.SelectedPoles.Last().Key,vm.AdvancedCandidate!.Pole.Key);
        Assert.Single(vm.AnalysisResultPlot!.Annotations); Assert.Single(vm.AnalysisResidualPlot!.Annotations);
        Assert.DoesNotContain("已保存",vm.AdvancedSelectionSummary);
        vm.AnalysisMinimum="20"; vm.AnalysisMaximum="450";
        vm.ExportAnalysisCommand.Execute(null); Assert.Equal(ExportSource.AdvancedModes,vm.SelectedExportSource!.Kind);
        Assert.True(await vm.ExportResultsAsync(Path.Combine(directory,"modes.csv")),vm.ErrorMessage);
        vm.ShowExportDiagnostics=true;
        vm.SelectedExportContent=vm.ExportContents.Single(c=>c.Kind==ExportContent.Stability);
        Assert.True(await vm.ExportResultsAsync(Path.Combine(directory,"scan.csv")),vm.ErrorMessage);
        Assert.Contains("frequency_change_relative",await File.ReadAllTextAsync(Path.Combine(directory,"scan.csv")));
        vm.SelectedExportContent=vm.ExportContents.Single(c=>c.Kind==ExportContent.Comparison);
        Assert.True(await vm.ExportResultsAsync(Path.Combine(directory,"curves.csv")),vm.ErrorMessage);
        Assert.True(await vm.SaveProjectAsync(ProjectPath),vm.ErrorMessage);
        var copy=new MainWindowViewModel(); Assert.True(await copy.OpenProjectAsync(ProjectPath),copy.ErrorMessage);
        Assert.Equal(AnalysisFitKind.Advanced,copy.AnalysisMethod.Kind);
        Assert.Equal(result.Samples,copy.AdvancedModal!.Samples); Assert.Equal(result.SourceFingerprint,copy.AdvancedModal.SourceFingerprint);
        Assert.Equal("10",copy.AnalysisMinimum); Assert.Equal("500",copy.AnalysisMaximum); Assert.False(copy.IsDirty);
        var saved=copy.AdvancedModal; copy.AnalysisMinimum="-"; await copy.RunAnalysisAsync(); Assert.Same(saved,copy.AdvancedModal);
        copy.AnalysisMinimum="10"; var before=copy.AdvancedModal; await copy.RunAnalysisAsync(new CancellationToken(true)); Assert.Same(before,copy.AdvancedModal);
        Assert.True(copy.AddMeasurement()); Assert.Null(copy.AdvancedModal);
    }
    [Fact]
    public async Task CorruptedProvenanceAndStabilityEvidenceAreRejected()
    {
        await new ProjectStore().SaveFileAsync(ProjectPath,Project()); var vm=new MainWindowViewModel(); await vm.OpenProjectAsync(ProjectPath);
        vm.AnalysisMethod=vm.AnalysisMethods.Single(m=>m.Kind==AnalysisFitKind.Advanced); await vm.RunAnalysisAsync(); Assert.True(await vm.SaveProjectAsync(ProjectPath),vm.ErrorMessage);
        var json=JsonNode.Parse(await File.ReadAllTextAsync(ProjectPath))!;
        var advanced=json["measurements"]![0]!["advancedModal"]!;
        advanced["sourceFingerprint"]=new string('0',64); await File.WriteAllTextAsync(ProjectPath,json.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(()=>new ProjectStore().ReadFileAsync(ProjectPath));
        advanced["sourceFingerprint"]=vm.AdvancedModal!.SourceFingerprint;
        var pole=advanced["orders"]!.AsArray().SelectMany(o=>o!["poles"]!.AsArray()).First(p=>p!["previousIndex"] is not null)!;
        pole["frequencyChange"]=99; await File.WriteAllTextAsync(ProjectPath,json.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(()=>new ProjectStore().ReadFileAsync(ProjectPath));
    }
    public void Dispose()=>Directory.Delete(directory,true);
}
