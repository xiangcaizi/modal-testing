using System.IO;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed class AdvancedSharedWorkflowTests : IDisposable
{
    private readonly string directory=Directory.CreateTempSubdirectory("shared-advanced-").FullName;
    private string ProjectPath=>Path.Combine(directory,"shared.mtproj");
    private async Task<MainWindowViewModel> Scan()
    {
        var items=AdvancedSharedFixture.Create();await new ProjectStore().SaveFileAsync(ProjectPath,new ModalProject(items,items[0].Definition.Id));
        var vm=new MainWindowViewModel();Assert.True(await vm.OpenProjectAsync(ProjectPath),vm.ErrorMessage);
        vm.UseSharedAdvanced=true;vm.SharedFrequencyTolerance="1.2";vm.SharedDampingTolerance="12";vm.SharedReferenceConfirmed=true;await vm.ScanSharedAdvancedAsync();
        Assert.False(vm.HasError,vm.ErrorMessage);Assert.NotNull(vm.AdvancedSharedModal);return vm;
    }
    [Fact]
    public async Task ScanReconstructExportSaveReopenAndInvalidateOnlyUsedInputs()
    {
        var vm=await Scan();var scan=vm.AdvancedSharedModal!;Assert.Equal(3,scan.Channels.Count);Assert.Empty(scan.Scan.Selected);
        vm.SuggestSharedAdvancedCommand.Execute(null);await vm.ReconstructSharedAdvancedAsync();Assert.False(vm.HasError,vm.ErrorMessage);
        var result=vm.AdvancedSharedModal!;Assert.Equal(6,result.Scan.Selected.Count);Assert.True(result.EqualChannelError<.02);
        Assert.Equal(3,vm.SharedComplexRows.Count);
        vm.SelectPole(result.Scan.SelectedPoles.Last().Key,true);Assert.Equal(result.Scan.SelectedPoles.Last().Key,vm.SharedCandidate!.Pole.Key);
        Assert.Equal(vm.SharedCandidate.Pole.Key,vm.SharedAdvancedMode!.Key);Assert.Single(vm.SharedAdvancedFitPlot!.Annotations);
        Assert.Contains("已计算",vm.SharedAdvancedSelection);Assert.DoesNotContain("已保存",vm.SharedAdvancedSelection);Assert.NotNull(vm.SharedAdvancedResidualPlot);
        vm.ExportSharedAdvancedCommand.Execute(null);Assert.Equal(ExportSource.AdvancedSharedModes,vm.SelectedExportSource!.Kind);Assert.False(vm.CanGenerateReport);
        foreach(var content in new[]{ExportContent.Stability,ExportContent.Parameters,ExportContent.Comparison,ExportContent.Shapes,ExportContent.ModePairs})
        {
            vm.ShowExportDiagnostics=true;vm.SelectedExportContent=vm.ExportContents.Single(c=>c.Kind==content);var path=Path.Combine(directory,content+".csv");
            Assert.True(await vm.ExportResultsAsync(path),vm.ErrorMessage);var csv=await File.ReadAllTextAsync(path);
            Assert.Contains("group_fingerprint",csv);Assert.Contains(AdvancedSharedModalResult.Algorithm,csv);
            Assert.Contains(result.Input.Fingerprint,csv);Assert.Contains("P3",csv);
            if(content==ExportContent.Stability){Assert.Contains("equal_channel_complex_mac",csv);Assert.Contains("order_residue_real",csv);}
        }
        Assert.True(await vm.SaveProjectAsync(ProjectPath),vm.ErrorMessage);
        var copy=new MainWindowViewModel();Assert.True(await copy.OpenProjectAsync(ProjectPath),copy.ErrorMessage);Assert.True(copy.UseSharedAdvanced);
        Assert.Equal(result.Input.Fingerprint,copy.AdvancedSharedModal!.Input.Fingerprint);Assert.False(copy.IsDirty);
        Assert.Equal(result.Consistency!.Evidence,copy.AdvancedSharedModal.Consistency!.Evidence);
        Assert.Equal(15,copy.SharedModePairs.Count);Assert.Equal("1.2",copy.SharedFrequencyTolerance);Assert.Equal("12",copy.SharedDampingTolerance);
        for(var i=0;i<3;i++)Assert.Equal(result.Channels[i].Samples,copy.AdvancedSharedModal.Channels[i].Samples);
        Assert.NotNull(ProjectStore.WithSignals(copy.CaptureProject(),null).AdvancedSharedModal);
        Assert.True(copy.ApplyMeasurement());Assert.NotNull(copy.AdvancedSharedModal);
        Assert.True(copy.AddMeasurement());Assert.Same(copy.AdvancedSharedModal,copy.CaptureProject().AdvancedSharedModal);
        Assert.NotNull(copy.AdvancedSharedModal);Assert.True(copy.DeleteCurrentMeasurement(_=>true));Assert.NotNull(copy.AdvancedSharedModal);
        copy.SelectedMeasurement=copy.Measurements.First();Assert.True(copy.DeleteCurrentMeasurement(_=>true));Assert.Null(copy.AdvancedSharedModal);
    }
    [Fact]
    public async Task FailedAndCancelledOperationsPreserveOldSnapshotAndDirtyState()
    {
        var vm=await Scan();Assert.True(await vm.SaveProjectAsync(ProjectPath),vm.ErrorMessage);var before=vm.AdvancedSharedModal;
        vm.SharedMaximum="-";await vm.ScanSharedAdvancedAsync();Assert.Same(before,vm.AdvancedSharedModal);Assert.False(vm.IsDirty);
        vm.SharedMaximum="500";await vm.ScanSharedAdvancedAsync(new CancellationToken(true));Assert.Same(before,vm.AdvancedSharedModal);
        vm.SuggestSharedAdvancedCommand.Execute(null);await vm.ReconstructSharedAdvancedAsync(new CancellationToken(true));Assert.Same(before,vm.AdvancedSharedModal);Assert.False(vm.IsDirty);
        Assert.Throws<ArgumentException>(()=>ResultExport.Prepare(vm.CaptureProject(),new(ExportSource.AdvancedSharedModes,ExportContent.Parameters,ExportFormat.Csv)));
        var d=vm.CurrentMeasurement!;vm.MeasurementSetup.ResponsePoint="Changed";Assert.True(vm.ApplyMeasurement());Assert.Null(vm.AdvancedSharedModal);
    }
    [Fact]
    public async Task LegacyScanNeedsExplicitAssessmentAndCancelledAssessmentPreservesIt()
    {
        var vm=await Scan();Assert.True(await vm.SaveProjectAsync(ProjectPath));var json=JsonNode.Parse(await File.ReadAllTextAsync(ProjectPath))!;
        json["workbench"]!["singleAnalysis"] = null; json["workbench"]!["commonMethod"] = null;
        json["version"]=21;json["advancedSharedModal"]!.AsObject().Remove("currentResult");json["advancedSharedModal"]!.AsObject().Remove("consistency");await File.WriteAllTextAsync(ProjectPath,json.ToJsonString());
        var legacyBytes=await File.ReadAllBytesAsync(ProjectPath);var legacy=new MainWindowViewModel();Assert.True(await legacy.OpenProjectAsync(ProjectPath),legacy.ErrorMessage);
        Assert.Null(legacy.AdvancedSharedModal!.Consistency);Assert.False(legacy.SuggestSharedAdvancedCommand.CanExecute(null));
        var before=legacy.AdvancedSharedModal;await legacy.AssessSharedConsistencyAsync(new CancellationToken(true));Assert.Same(before,legacy.AdvancedSharedModal);Assert.False(legacy.IsDirty);
        legacy.SharedMinimumMac="-";await legacy.AssessSharedConsistencyAsync();Assert.Same(before,legacy.AdvancedSharedModal);Assert.False(legacy.IsDirty);
        legacy.SharedMinimumMac="0.96";await legacy.AssessSharedConsistencyAsync();Assert.NotNull(legacy.AdvancedSharedModal!.Consistency);Assert.Equal(.96,legacy.AdvancedSharedModal.Consistency.Options.MinimumMac);
        Assert.Equal(before.Scan.Poles,legacy.AdvancedSharedModal.Scan.Poles);Assert.True(legacy.SuggestSharedAdvancedCommand.CanExecute(null));Assert.True(legacy.ProjectRequiresSaveAs);
        Assert.True(await legacy.SaveProjectAsync(Path.Combine(directory,"upgraded.mtproj")),legacy.ErrorMessage);Assert.Equal(legacyBytes,await File.ReadAllBytesAsync(ProjectPath));
    }
    [Theory]
    [InlineData("fingerprint")]
    [InlineData("version")]
    [InlineData("pole")]
    [InlineData("selection")]
    [InlineData("consistency_version")]
    [InlineData("consistency_order")]
    [InlineData("consistency_channel")]
    [InlineData("consistency_pole")]
    [InlineData("consistency_options")]
    public async Task CorruptedSourcesEvidenceAndSelectionsAreRejected(string mutation)
    {
        var vm=await Scan();vm.SuggestSharedAdvancedCommand.Execute(null);await vm.ReconstructSharedAdvancedAsync();Assert.True(await vm.SaveProjectAsync(ProjectPath),vm.ErrorMessage);
        var json=JsonNode.Parse(await File.ReadAllTextAsync(ProjectPath))!;var group=json["advancedSharedModal"]!;
        switch(mutation)
        {
            case "fingerprint": group["inputFingerprint"]=new string('0',64);break;
            case "version": json["version"]=20;break;
            case "pole": group["orders"]!.AsArray().SelectMany(o=>o!["poles"]!.AsArray()).First(p=>p!["previousIndex"] is not null)!["frequencyChange"]=99;break;
            case "selection": group["channels"]![1]!["residues"]!.AsArray().RemoveAt(0);break;
            case "consistency_version": json["version"]=21;break;
            case "consistency_order": group["consistency"]!["estimates"]!.AsArray().RemoveAt(0);break;
            case "consistency_channel": group["consistency"]!["estimates"]!.AsArray().First(e=>e!["failure"] is null)!["channels"]![0]!["measurementId"]=Guid.NewGuid();break;
            case "consistency_pole": group["consistency"]!["estimates"]!.AsArray().First(e=>e!["failure"] is null)!["channels"]![0]!["residues"]![0]!["poleKey"]="999:0";break;
            case "consistency_options": group["consistency"]!["options"]!["minimumMac"]=-1;break;
        }
        await File.WriteAllTextAsync(ProjectPath,json.ToJsonString());await Assert.ThrowsAsync<FormatException>(()=>new ProjectStore().ReadFileAsync(ProjectPath));
    }
    public void Dispose()=>Directory.Delete(directory,true);
}
