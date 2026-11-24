using System.IO;
using System.IO.Compression;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;
public sealed class DynamicsExportWorkflowTests : IDisposable
{
    private readonly string directory=Directory.CreateTempSubdirectory("dynamics-workflow-").FullName;
    [Fact]
    public async Task ReviewFailureCanExportRefinedParametersAndPackageWithoutAdoptionOrChangingProject()
    {
        var m=NoisySharedFixture.Create(.001)[1];var projectPath=Path.Combine(directory,"source.mtproj");
        await new ProjectStore().SaveFileAsync(projectPath,new([m],m.Definition.Id));
        var vm=new MainWindowViewModel();Assert.True(await vm.OpenProjectAsync(projectPath),vm.ErrorMessage);
        vm.AnalysisMethod=vm.AnalysisMethods.Single(m=>m.Kind==AnalysisFitKind.Advanced);vm.AdvancedHighOrder="20";
        await vm.RunAnalysisAsync();vm.SuggestAdvancedCommand.Execute(null);
        foreach(var candidate in vm.AdvancedRows.Where(r=>r.Included).Skip(1)) candidate.Included=false;
        await vm.ReconstructAdvancedAsync();vm.SingleNoiseConfirmed=true;await vm.RefineSingleAsync(SharedRefinementWeighting.H1OutputNoise);
        Assert.False(vm.HasError,vm.ErrorMessage);var original=vm.AdvancedModal!;var refined=original.Refinement!;
        Assert.NotNull(refined);Assert.False(original.CanAdoptRefinement);
        Assert.True(await vm.SaveProjectAsync(projectPath));Assert.False(vm.IsDirty);
        vm.ExportSingleRefinementCommand.Execute(null);
        Assert.False(vm.EnglishDynamicsTable);
        var chinesePath=Path.Combine(directory,"精修参数.csv");Assert.True(await vm.ExportResultsAsync(chinesePath),vm.ErrorMessage);
        var chineseRow=Assert.Single(ExportCsv.Read(await File.ReadAllTextAsync(chinesePath)));
        Assert.Equal("复数精修结果",chineseRow["结果来源"]);Assert.Equal("需复核",chineseRow["复核状态"]);
        vm.EnglishDynamicsTable=true;
        Assert.Equal(ExportContent.DynamicsParameters,vm.SelectedExportContent.Kind);
        Assert.Equal(DynamicsResultSelection.Refinement,vm.SelectedDynamicsResult.Kind);
        Assert.Equal(3,vm.ExportContents.Count);Assert.Contains("可导出",vm.DynamicsExportStatus);
        var path=Path.Combine(directory,"refined.csv");Assert.True(await vm.ExportResultsAsync(path),vm.ErrorMessage);
        var row=Assert.Single(ExportCsv.Read(await File.ReadAllTextAsync(path)));
        Assert.Equal("refinement",row["result_origin"]);Assert.Equal("needs-review",row["review_status"]);
        Assert.Equal(refined.Data.Poles[0].FrequencyHz,row.Number("frequency_hz"));
        Assert.Equal(refined.Data.Channels[0].Residues[0].Real,row.Number("residue_real_m_per_n_s"));
        Assert.Same(original,vm.AdvancedModal);Assert.False(original.RefinementAdopted);Assert.False(vm.IsDirty);
        vm.SelectedExportContent=vm.ExportContents.Single(c=>c.Kind==ExportContent.DynamicsPackage);
        Assert.Equal(".zip",vm.ExportExtension);Assert.Contains("Refinement",vm.SuggestedExportName);
        var package=Path.Combine(directory,"refined.zip");Assert.True(await vm.ExportResultsAsync(package),vm.ErrorMessage);
        using(var zip=ZipFile.OpenRead(package))
        using(var json=JsonDocument.Parse(zip.GetEntry("model.json")!.Open()))
        {
            var root=json.RootElement;Assert.Equal("needs-review",root.GetProperty("review_status").GetString());
            Assert.False(root.GetProperty("adopted").GetBoolean());Assert.False(root.GetProperty("adoption_eligible").GetBoolean());
            Assert.NotEmpty(root.GetProperty("review_reason").GetString()!);
            Assert.Equal(refined.Data.Poles[0].FrequencyHz,root.GetProperty("modes")[0].GetProperty("frequency_hz").GetDouble());
        }
        vm.SelectedDynamicsResult=vm.DynamicsResults.Single(r=>r.Kind==DynamicsResultSelection.Original);
        Assert.Equal("原识别结果",vm.DynamicsExportStatus);Assert.Contains("Original",vm.SuggestedExportName);
        vm.SelectedExportContent=vm.ExportContents.Single(c=>c.Kind==ExportContent.DynamicsComparison);
        Assert.Equal(".csv",vm.ExportExtension);
        var curves=Path.Combine(directory,"original.csv");Assert.True(await vm.ExportResultsAsync(curves),vm.ErrorMessage);
        var first=ExportCsv.Read(await File.ReadAllTextAsync(curves))[0];Assert.Equal(original.Samples[0].Value.Real,first.Number("model_real_m_per_n"));
        Assert.False(vm.IsDirty);
        vm.ShowExportDiagnostics=true;Assert.Contains(vm.ExportContents,c=>c.Kind==ExportContent.RefinementParameters);
        vm.ShowExportDiagnostics=false;Assert.Equal(3,vm.ExportContents.Count);
        Assert.True(await vm.OpenProjectAsync(projectPath),vm.ErrorMessage);Assert.NotNull(vm.AdvancedModal!.Refinement);
        Assert.True(vm.PrepareDynamicsExport(true));vm.ClearSingleRefinementCommand.Execute(null);
        Assert.Equal(DynamicsResultSelection.Original,vm.SelectedDynamicsResult.Kind);Assert.Single(vm.DynamicsResults);
    }
    public void Dispose()=>Directory.Delete(directory,true);
}
