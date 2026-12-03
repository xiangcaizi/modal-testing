using System.IO;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;
public sealed partial class CmifWorkflowTests : IDisposable
{
    private readonly string directory=Directory.CreateTempSubdirectory("cmif-workflow-").FullName;
    private string ProjectPath=>Path.Combine(directory,"matrix.mtproj");
    private async Task<MainWindowViewModel> Calculate()
    {
        var items=CmifFixture.Create();await new ProjectStore().SaveFileAsync(ProjectPath,new ModalProject(items,items[0].Definition.Id));
        var vm=new MainWindowViewModel();Assert.True(await vm.OpenProjectAsync(ProjectPath),vm.ErrorMessage);vm.SharedMinimum="80";vm.SharedMaximum="120";
        vm.MatrixConditionsConfirmed=true;await vm.CalculateCmifAsync();Assert.False(vm.HasError,vm.ErrorMessage);Assert.NotNull(vm.Cmif);return vm;
    }
    [Fact]
    public async Task MatrixReopensExportsAndPreservesOldResultOnFailedOrCancelledRecalculation()
    {
        var vm=await Calculate();var result=vm.Cmif!;Assert.True(vm.IsDirty);Assert.Equal(2,vm.MatrixPreview!.Count);
        Assert.True(await vm.SaveProjectAsync(ProjectPath),vm.ErrorMessage);var copy=new MainWindowViewModel();Assert.True(await copy.OpenProjectAsync(ProjectPath),copy.ErrorMessage);
        Assert.False(copy.IsDirty);Assert.Equal(result.Input.Fingerprint,copy.Cmif!.Input.Fingerprint);Assert.Equal("80",copy.SharedMinimum);
        Assert.All(result.SingularValues.Select((v,k)=>(v,k)),pair=>Assert.Equal(pair.v,copy.Cmif.SingularValues[pair.k]));
        copy.ExportCmifCommand.Execute(null);Assert.False(copy.CanGenerateReport);Assert.False(copy.CanChooseExportUnit);Assert.Single(copy.ExportFormats);
        var output=Path.Combine(directory,"cmif.csv");Assert.True(await copy.ExportResultsAsync(output),copy.ErrorMessage);
        var csv=await File.ReadAllTextAsync(output);Assert.Contains("sigma_squared_m2_per_n2",csv);Assert.Contains(result.Input.Fingerprint,csv);Assert.Contains("H11",csv);
        var before=copy.Cmif;await copy.CalculateCmifAsync(new CancellationToken(true));Assert.Same(before,copy.Cmif);Assert.False(copy.IsDirty);
        copy.SharedMaximum="-";await copy.CalculateCmifAsync();Assert.Same(before,copy.Cmif);Assert.False(copy.IsDirty);
        copy.SharedMaximum="120";copy.SharedSelections[0].IsSelected=false;Assert.Contains("缺失",copy.MatrixInspection);copy.MatrixConditionsConfirmed=true;
        await copy.CalculateCmifAsync();Assert.Same(before,copy.Cmif);Assert.Contains("缺失",copy.ErrorMessage);
        copy.MeasurementSetup.ResponsePoint="Changed";Assert.True(copy.ApplyMeasurement());Assert.Null(copy.Cmif);
    }
    [Theory]
    [InlineData("version")] [InlineData("fingerprint")] [InlineData("identity")] [InlineData("negative")] [InlineData("order")] [InlineData("count")] [InlineData("algorithm")]
    public async Task InconsistentStoredMatricesAreRejected(string mutation)
    {
        var vm=await Calculate();Assert.True(await vm.SaveProjectAsync(ProjectPath));var json=JsonNode.Parse(await File.ReadAllTextAsync(ProjectPath))!;var cmif=json["cmif"]!;
        switch(mutation)
        {
            case "version":json["version"]=22;break;
            case "fingerprint":cmif["inputFingerprint"]="wrong";break;
            case "identity":cmif["measurementIds"]![0]=Guid.NewGuid();break;
            case "negative":cmif["singularValues"]![0]![0]=-1;break;
            case "order":cmif["singularValues"]![0]![1]=99;break;
            case "count":cmif["singularValues"]!.AsArray().RemoveAt(0);break;
            case "algorithm":cmif["algorithm"]="unknown";break;
        }
        await File.WriteAllTextAsync(ProjectPath,json.ToJsonString());await Assert.ThrowsAsync<FormatException>(()=>new ProjectStore().ReadFileAsync(ProjectPath));
    }
    [Fact]
    public async Task LegacyVersionRequiresSaveAsAndDataArchiveRetainsCmif()
    {
        var vm=await Calculate();Assert.True(await vm.SaveProjectAsync(ProjectPath));
        var copyPath=Path.Combine(directory,"copy.mtproj");Assert.True(await vm.SaveProjectAsync(copyPath),vm.ErrorMessage);
        Assert.NotNull((await new ProjectStore().ReadFileAsync(copyPath)).Cmif);
        var json=JsonNode.Parse(await File.ReadAllTextAsync(ProjectPath))!;json["version"]=22;json.AsObject().Remove("cmif");
        json["workbench"]!["singleAnalysis"] = null; json["workbench"]!["commonMethod"] = null;
        await File.WriteAllTextAsync(ProjectPath,json.ToJsonString());
        var bytes=await File.ReadAllBytesAsync(ProjectPath);Assert.True(await vm.OpenProjectAsync(ProjectPath),vm.ErrorMessage);Assert.Null(vm.Cmif);Assert.True(vm.ProjectRequiresSaveAs);
        Assert.True(await vm.SaveProjectAsync(Path.Combine(directory,"upgrade.mtproj")),vm.ErrorMessage);Assert.Equal(bytes,await File.ReadAllBytesAsync(ProjectPath));
    }
    [Fact]
    public async Task DraftChangesIdentifyReasonsWithoutMutatingTheSavedCalculation()
    {
        var vm = await Calculate(); Assert.True(await vm.SaveProjectAsync(ProjectPath));
        var result = vm.Cmif; var plot = vm.CmifPlot; var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.False(vm.CmifNeedsRecalculation); Assert.Contains("一致", vm.CmifSettingsStatus);
        vm.SharedMinimum = "8e1"; vm.SharedMaximum = "120.000";
        Assert.False(vm.CmifNeedsRecalculation);
        vm.SharedMaximum = "110";
        Assert.True(vm.CmifNeedsRecalculation); Assert.Contains("计算频段", vm.CmifSettingsStatus); Assert.Contains("上次", vm.CmifSettingsStatus);
        Assert.Contains(nameof(vm.CmifSettingsStatus), changed); Assert.False(vm.IsDirty);
        vm.SharedSelections[0].IsSelected = false;
        Assert.Contains("勾选频响项", vm.CmifSettingsStatus);
        await vm.CalculateCmifAsync(); Assert.Same(result, vm.Cmif); Assert.Same(plot, vm.CmifPlot); Assert.True(vm.CmifNeedsRecalculation);
        vm.SharedSelections[0].IsSelected = true; vm.SharedMaximum = "120";
        Assert.False(vm.CmifNeedsRecalculation); Assert.Contains("重新确认", vm.CmifSettingsStatus);
        vm.MatrixConditionsConfirmed = true; Assert.Contains("一致", vm.CmifSettingsStatus);
        vm.SharedMinimum = "NaN"; Assert.True(vm.CmifNeedsRecalculation);
        Assert.True(await vm.OpenProjectAsync(ProjectPath)); Assert.False(vm.CmifNeedsRecalculation); Assert.False(vm.IsDirty);
        vm.SharedMaximum = "110"; vm.MatrixConditionsConfirmed = true; await vm.CalculateCmifAsync();
        Assert.False(vm.CmifNeedsRecalculation); Assert.Equal(110, vm.Cmif!.Input.MaximumHz);
        vm.ClearCmifCommand.Execute(null); Assert.False(vm.CmifNeedsRecalculation); Assert.Contains("尚未计算", vm.CmifSettingsStatus);
    }
    [Fact]
    public async Task DeletingOnlyAnInputInvalidatesCmifAndExplainsIt()
    {
        var vm=await Calculate();var result=vm.Cmif;Assert.True(vm.AddMeasurement());Assert.Same(result,vm.Cmif);
        Assert.True(vm.DeleteCurrentMeasurement(_=>true));Assert.Same(result,vm.Cmif);
        vm.SelectedMeasurement=vm.Measurements.Single(m=>m.Id==result!.Input.Measurements[0].Definition.Id);
        Assert.True(vm.DeleteCurrentMeasurement(message=>{Assert.Contains("CMIF",message);return true;}));Assert.Null(vm.Cmif);
    }
    public void Dispose()=>Directory.Delete(directory,true);
}
