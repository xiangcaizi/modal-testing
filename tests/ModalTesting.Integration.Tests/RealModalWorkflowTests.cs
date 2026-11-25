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
        Assert.Equal(ExportContent.DynamicsParameters,vm.SelectedExportContent.Kind);
        Assert.DoesNotContain(vm.ExportContents,c=>c.Kind==ExportContent.DynamicsPackage);
        Assert.Equal(SingleModalResultKind.RealModal,vm.AdvancedModal!.CurrentResult);
        Assert.True(await vm.ExportResultsAsync(PathOf("参数.csv")),vm.ErrorMessage);Assert.False(vm.IsDirty);
        var rows=ExportCsv.Read(await File.ReadAllTextAsync(PathOf("参数.csv")));
        Assert.Equal(2/.7,rows[0].Number("等效质量 m (kg)"),5);
        Assert.Equal(-3.5/1.2,rows[1].Number("等效质量 m (kg)"),5);
        Assert.Contains("传递",rows[1]["参数含义"]);
        Assert.Equal(vm.CurrentEquivalentParameters[1].MassKg,rows[1].Number("等效质量 m (kg)"));
        Assert.Equal(vm.AdvancedModal.RealModal.Samples,vm.AdvancedModal.CurrentSamples);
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
        vm.ExportRealModalCommand.Execute(null);Assert.True(await vm.ExportResultsAsync(PathOf("review.csv")),vm.ErrorMessage);
        var row=ExportCsv.Read(await File.ReadAllTextAsync(PathOf("review.csv")))[0];Assert.Equal("需复核",row["复核状态"]);
        Assert.Equal(SingleModalResultKind.RealModal,vm.AdvancedModal.CurrentResult);
        Assert.Contains(vm.CurrentEquivalentParameters,p=>p.MassKg is null && p.Status.Contains("贡献为零"));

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

    [Fact]
    public async Task CurrentSelectionPreservesPendingEditsAndSurvivesNamedVersionAndProjectRoundTrip()
    {
        var vm=await Prepare();await vm.FitRealModalAsync();var real=vm.AdvancedModal!.RealModal!.Data;
        await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        Assert.Equal(SingleModalResultKind.ComplexRefinement,vm.AdvancedModal!.CurrentResult);
        Assert.True(vm.SelectSingleModalResult(SingleModalResultKind.RealModal));
        vm.RealModalNonnegative=true;vm.AdvancedHighOrder="10";var row=vm.AdvancedRows.First(r=>r.Included);row.Included=false;
        Assert.True(vm.SelectSingleModalResult(SingleModalResultKind.Original));
        Assert.Equal("10",vm.AdvancedHighOrder);Assert.True(vm.RealModalNonnegative);Assert.False(row.Included);Assert.True(vm.SingleSelectionPending);
        Assert.Equal(JsonSerializer.Serialize(real),JsonSerializer.Serialize(vm.AdvancedModal!.RealModal!.Data));
        Assert.True(vm.SelectSingleModalResult(SingleModalResultKind.RealModal));
        vm.AdvancedHighOrder="8";row.Included=true;vm.AnalysisVersionName="当前实模态";Assert.True(vm.SaveSingleAnalysisVersion());
        Assert.Equal(vm.CurrentModalParameters.Select(p=>p.FrequencyHz),vm.VersionA!.Modes.Select(p=>p.FrequencyHz));
        Assert.True(await vm.SaveProjectAsync(PathOf("current.mtproj")));Assert.True(await vm.OpenProjectAsync(PathOf("current.mtproj")));
        Assert.Equal(SingleModalResultKind.RealModal,vm.AdvancedModal!.CurrentResult);
        Assert.Equal(SingleModalResultKind.RealModal,vm.VersionA!.Single!.CurrentResult);
        Assert.True(vm.SelectSingleModalResult(SingleModalResultKind.Original));
        var prior=vm.AdvancedModal;await vm.FitRealModalAsync(new(true));Assert.Same(prior,vm.AdvancedModal);
    }

    [Fact]
    public async Task LegacyProjectKeepsItsPreviousChoiceAndInvalidCurrentChoiceCannotLoad()
    {
        var vm=await Prepare();await vm.FitRealModalAsync();Assert.True(await vm.SaveProjectAsync(PathOf("v36.mtproj")));
        var root=JsonNode.Parse(await File.ReadAllTextAsync(PathOf("v36.mtproj")))!;
        root["version"]=35;root["measurements"]![0]!["advancedModal"]!.AsObject().Remove("currentResult");
        await File.WriteAllTextAsync(PathOf("v35.mtproj"),root.ToJsonString());
        Assert.True(await vm.OpenProjectAsync(PathOf("v35.mtproj")),vm.ErrorMessage);Assert.True(vm.ProjectRequiresSaveAs);
        Assert.Equal(SingleModalResultKind.Original,vm.AdvancedModal!.CurrentResult);Assert.True(vm.HasRealModal);
        root["version"]=36;root["measurements"]![0]!["advancedModal"]!["currentResult"]="ComplexRefinement";
        await File.WriteAllTextAsync(PathOf("invalid-current.mtproj"),root.ToJsonString());var prior=vm.AdvancedModal;
        Assert.False(await vm.OpenProjectAsync(PathOf("invalid-current.mtproj")));Assert.Same(prior,vm.AdvancedModal);
    }

    [Theory][InlineData(true)][InlineData(false)]
    public async Task CurrentExportUsesRealModelAndChineseTableDistinguishesNormalization(bool transfer)
    {
        var vm=await Prepare(transfer);vm.SelectedRealModalBasisKind=transfer?RealModalBasis.TransferUnitMass:RealModalBasis.DrivingPoint;
        await vm.FitRealModalAsync();Assert.False(vm.HasError,vm.ErrorMessage);Assert.True(await vm.SaveProjectAsync(PathOf("saved.mtproj")));
        Assert.True(await vm.OpenProjectAsync(PathOf("saved.mtproj")));vm.ExportAnalysisCommand.Execute(null);
        Assert.Equal(DynamicsResultSelection.RealModal,vm.SelectedDynamicsResult.Kind);Assert.False(vm.EnglishDynamicsTable);
        Assert.Equal(ExportContent.DynamicsParameters,vm.SelectedExportContent.Kind);Assert.True(await vm.ExportResultsAsync(PathOf("参数.csv")),vm.ErrorMessage);
        var row=ExportCsv.Read(await File.ReadAllTextAsync(PathOf("参数.csv")))[0];
        Assert.Equal("实模态动力学结果",row["结果来源"]);Assert.Contains(transfer?"传递":"测点",row["参数含义"]);
        Assert.Equal(transfer?2/.7:2,row.Number("等效质量 m (kg)"),6);
        vm.OpenRealModalFromExportCommand.Execute(null);Assert.Equal(2,vm.SelectedTab);Assert.True(vm.IsAdvancedAnalysis);Assert.True(vm.ConsumeRealModalNavigationRequest());
        Assert.False(vm.IsDirty);Assert.True(vm.PrepareDynamicsExport(false));Assert.Equal(DynamicsResultSelection.Original,vm.SelectedDynamicsResult.Kind);
        Assert.True(vm.PrepareCurrentDynamicsExport());Assert.Equal(DynamicsResultSelection.Original,vm.SelectedDynamicsResult.Kind);
        Assert.Equal(SingleModalResultKind.Original,vm.AdvancedModal!.CurrentResult);
        Assert.True(vm.SelectSingleModalResult(SingleModalResultKind.RealModal));
        Assert.True(vm.PrepareCurrentDynamicsExport());Assert.Equal(DynamicsResultSelection.RealModal,vm.SelectedDynamicsResult.Kind);
    }
}
