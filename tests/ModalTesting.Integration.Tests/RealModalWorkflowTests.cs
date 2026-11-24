using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;
public sealed class RealModalWorkflowTests : IDisposable
{
    private readonly string directory=Directory.CreateTempSubdirectory("real-modal-").FullName;
    private string PathOf(string name)=>Path.Combine(directory,name);
    private async Task<MainWindowViewModel> Prepare(bool transfer=true,int polarity=1)
    {
        await new ProjectStore().SaveFileAsync(PathOf("input.mtproj"),RealModalFixture.Project(RealModalFixture.Create(transfer,polarity),drivingPoint:!transfer));
        var vm=new MainWindowViewModel();Assert.True(await vm.OpenProjectAsync(PathOf("input.mtproj")),vm.ErrorMessage);return vm;
    }
    [Fact]
    public async Task TransferFitSaveReopenAndExplicitExportPreserveNormalizationAndParticipation()
    {
        var vm=await Prepare();var original=vm.AdvancedModal!;var adopted=original.RefinementAdopted;
        await vm.FitRealModalAsync();Assert.False(vm.HasError,vm.ErrorMessage);Assert.True(vm.HasRealModal);
        Assert.Equal(original.Selected,vm.AdvancedModal!.Selected);Assert.Equal(adopted,vm.AdvancedModal.RefinementAdopted);
        Assert.All(vm.RealModalParameters,p=>Assert.Equal(1,p.MassKg));Assert.True(vm.RealModalParameters[1].ResponseGain<0);
        var serialized=JsonSerializer.Serialize(vm.AdvancedModal.RealModal!.Data);
        Assert.True(await vm.SaveProjectAsync(PathOf("fitted.mtproj")));Assert.True(await vm.OpenProjectAsync(PathOf("fitted.mtproj")));
        Assert.Equal(serialized,JsonSerializer.Serialize(vm.AdvancedModal!.RealModal!.Data));Assert.False(vm.IsDirty);
        vm.ExportRealModalCommand.Execute(null);Assert.Equal(DynamicsResultSelection.RealModal,vm.SelectedDynamicsResult.Kind);
        Assert.Equal(ExportContent.DynamicsPackage,vm.SelectedExportContent.Kind);Assert.Contains("归一化",vm.ExportSummary);
        Assert.True(await vm.ExportResultsAsync(PathOf("model.zip")),vm.ErrorMessage);Assert.False(vm.IsDirty);
        using(var zip=ZipFile.OpenRead(PathOf("model.zip")))
        using(var reader=new StreamReader(zip.GetEntry("parameters.csv")!.Open()))
        using(var json=JsonDocument.Parse(zip.GetEntry("model.json")!.Open()))
        {
            var csv=ExportCsv.Read(await reader.ReadToEndAsync());Assert.Equal(2,csv.Count);
            Assert.All(csv,r=>{Assert.Equal("TransferUnitMass",r["normalization"]);Assert.Equal(1,r.Number("mass_kg"));});
            Assert.True(csv[1].Number("response_gain")<0);
            Assert.Equal("响应点",csv[0]["response_point"]);Assert.Equal("敲击点",csv[0]["excitation_point"]);
            Assert.Equal(15,csv[0].Number("minimum_hz"));Assert.Equal(60,csv[0].Number("maximum_hz"));
            Assert.Equal("real-modal",json.RootElement.GetProperty("result_origin").GetString());
            Assert.Equal("TransferUnitMass",json.RootElement.GetProperty("real_modal").GetProperty("basis").GetString());
            Assert.Equal(JsonValueKind.Null,json.RootElement.GetProperty("modes")[0].GetProperty("effective_mass_kg").ValueKind);
        }
        var model=ResultExport.Prepare(vm.CaptureProject(),new(ExportSource.AdvancedModes,ExportContent.DynamicsParameters,ExportFormat.Csv,ResultSelection:DynamicsResultSelection.RealModal)).Dynamics!;
        Assert.All(model.Fitted,s=>Assert.InRange((model.ResponseAt(s.FrequencyHz)-s.Value).Magnitude,0,1e-17));
        vm.AnalysisVersionName="实模态归一化结果";Assert.True(vm.SaveSingleAnalysisVersion());
        Assert.True(await vm.SaveProjectAsync(PathOf("version.mtproj")));Assert.True(await vm.OpenProjectAsync(PathOf("version.mtproj")));
        Assert.NotNull(vm.VersionA!.Single!.RealModal);
        await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);Assert.Equal(serialized,JsonSerializer.Serialize(vm.AdvancedModal!.RealModal!.Data));
        await vm.ReconstructAdvancedAsync();Assert.False(vm.HasRealModal);Assert.DoesNotContain(vm.DynamicsResults,r=>r.Kind==DynamicsResultSelection.RealModal);
    }
    [Fact]
    public async Task DrivingPointAndReferencePolarityProducePositiveEquivalentMassAndSurviveReviewFailure()
    {
        var vm=await Prepare(false,-1);vm.SelectedRealModalBasisKind=RealModalBasis.DrivingPoint;vm.RealModalReverseForce=true;
        await vm.FitRealModalAsync();Assert.False(vm.HasError,vm.ErrorMessage);
        Assert.InRange(vm.RealModalParameters[0].MassKg!.Value,1.999,2.001);Assert.Equal(-1,vm.RealModalParameters[0].InputGain);
        var fit=vm.AdvancedModal!.RealModal;await vm.FitRealModalAsync(new(true));Assert.Same(fit,vm.AdvancedModal.RealModal);
        vm.RealModalReverseForce=false;await vm.FitRealModalAsync();Assert.True(vm.AdvancedModal.RealModal!.NeedsReview);
        vm.ExportRealModalCommand.Execute(null);Assert.True(await vm.ExportResultsAsync(PathOf("review.zip")),vm.ErrorMessage);
        using var zip=ZipFile.OpenRead(PathOf("review.zip"));using var json=JsonDocument.Parse(zip.GetEntry("model.json")!.Open());
        Assert.Equal("needs-review",json.RootElement.GetProperty("review_status").GetString());Assert.False(vm.AdvancedModal.RefinementAdopted);
    }
    [Theory][InlineData("version")][InlineData("fingerprint")][InlineData("basis")][InlineData("mass-forgery")]
    public async Task InvalidRealModelStateIsRejectedWithoutReplacingOpenProject(string change)
    {
        var vm=await Prepare();await vm.FitRealModalAsync();Assert.True(await vm.SaveProjectAsync(PathOf("valid.mtproj")));
        var root=JsonNode.Parse(await File.ReadAllTextAsync(PathOf("valid.mtproj")))!;var fit=root["measurements"]![0]!["advancedModal"]!["realModal"]!;
        if(change=="version") root["version"]=33;
        else if(change=="fingerprint") fit["sourceFingerprint"]="invalid";
        else if(change=="basis") fit["basis"]=99;
        else fit["modes"]![0]!["massKg"]=99;
        await File.WriteAllTextAsync(PathOf("invalid.mtproj"),root.ToJsonString());var before=vm.AdvancedModal;
        Assert.False(await vm.OpenProjectAsync(PathOf("invalid.mtproj")));Assert.Same(before,vm.AdvancedModal);
    }
    public void Dispose()=>Directory.Delete(directory,true);

    [Theory][InlineData(true)][InlineData(false)]
    public async Task CurrentExportUsesRealModelAndChineseTableDistinguishesNormalization(bool transfer)
    {
        var vm=await Prepare(transfer);vm.SelectedRealModalBasisKind=transfer?RealModalBasis.TransferUnitMass:RealModalBasis.DrivingPoint;
        await vm.FitRealModalAsync();Assert.False(vm.HasError,vm.ErrorMessage);Assert.True(await vm.SaveProjectAsync(PathOf("saved.mtproj")));
        Assert.True(await vm.OpenProjectAsync(PathOf("saved.mtproj")));vm.ExportAnalysisCommand.Execute(null);
        Assert.Equal(DynamicsResultSelection.RealModal,vm.SelectedDynamicsResult.Kind);Assert.False(vm.EnglishDynamicsTable);
        Assert.Equal(ExportContent.DynamicsParameters,vm.SelectedExportContent.Kind);Assert.True(await vm.ExportResultsAsync(PathOf("参数.csv")),vm.ErrorMessage);
        var row=ExportCsv.Read(await File.ReadAllTextAsync(PathOf("参数.csv")))[0];
        Assert.Equal("实模态动力学结果",row["结果来源"]);Assert.Contains(transfer?"单位质量归一化":"同点同向",row["参数归一化方式"]);
        Assert.Equal(transfer?1:2,row.Number(transfer?"归一化质量 m (kg)":"测点等效质量 m (kg)"),6);
        vm.OpenRealModalFromExportCommand.Execute(null);Assert.Equal(2,vm.SelectedTab);Assert.True(vm.IsAdvancedAnalysis);Assert.True(vm.ConsumeRealModalNavigationRequest());
        Assert.False(vm.IsDirty);Assert.True(vm.PrepareDynamicsExport(false));Assert.Equal(DynamicsResultSelection.Original,vm.SelectedDynamicsResult.Kind);
        Assert.True(vm.PrepareCurrentDynamicsExport());Assert.Equal(DynamicsResultSelection.RealModal,vm.SelectedDynamicsResult.Kind);
    }
}
