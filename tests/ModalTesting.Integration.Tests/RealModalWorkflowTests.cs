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
public sealed partial class RealModalWorkflowTests : IDisposable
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
    [Fact]
    public async Task CustomBoundsContinuePersistWithNamedVersionsAndExportTheirAppliedValues()
    {
        var vm=await Prepare();vm.RealMaximumDampingPercent="35";vm.ApplyRealModalDefaults();
        vm.RealModalBoundRows[0].MinimumHz="27.25";vm.RealModalBoundRows[0].MaximumHz="27.25";
        await vm.FitRealModalAsync();Assert.False(vm.HasError,vm.ErrorMessage);Assert.True(vm.ConsumeSingleModalResultsRequest());
        var first=vm.AdvancedModal!.RealModal!;Assert.Equal(ModalBoundState.Fixed,first.Boundaries[0].FrequencyState);Assert.Equal(.35,first.Bounds[0].MaximumDampingRatio,12);
        Assert.False(vm.RealModalSettingsPending);
        vm.SelectedRealModalSeedSource=vm.RealModalSeedSources.Single(o=>o.Kind==RealModalSeedSource.PreviousRealModal);
        vm.RealModalBoundRows[1].MaximumDampingPercent="45";Assert.True(vm.RealModalSettingsPending);
        Assert.True(vm.SelectSingleModalResult(SingleModalResultKind.Original));Assert.Equal("45",vm.RealModalBoundRows[1].MaximumDampingPercent);
        await vm.FitRealModalAsync();Assert.False(vm.HasError,vm.ErrorMessage);var fit=vm.AdvancedModal!.RealModal!;
        Assert.Equal(first.Data.Modes.Select(m=>m.FrequencyHz),fit.Data.Seeds.Select(m=>m.FrequencyHz));Assert.Equal("real-modal",fit.Data.SeedSource);
        Assert.True(fit.RelativeError<=first.RelativeError+1e-12);Assert.False(vm.RealModalSettingsPending);
        Assert.Contains("固定",vm.CurrentEquivalentDetail);Assert.Contains("实际范围",vm.CurrentEquivalentDetail);
        vm.AnalysisVersionName="自定义边界";Assert.True(vm.SaveSingleAnalysisVersion());
        var json=JsonSerializer.Serialize(fit.Data);Assert.True(await vm.SaveProjectAsync(PathOf("bounds.mtproj")));Assert.True(await vm.OpenProjectAsync(PathOf("bounds.mtproj")),vm.ErrorMessage);
        Assert.Equal(json,JsonSerializer.Serialize(vm.AdvancedModal!.RealModal!.Data));Assert.Equal(json,JsonSerializer.Serialize(vm.VersionA!.Single!.RealModal!.Data));Assert.False(vm.RealModalSettingsPending);
        Assert.Equal("45",vm.RealModalBoundRows[1].MaximumDampingPercent);
        Assert.True(vm.PrepareCurrentDynamicsExport());Assert.True(await vm.ExportResultsAsync(PathOf("范围.csv")),vm.ErrorMessage);
        var rows=ExportCsv.Read(await File.ReadAllTextAsync(PathOf("范围.csv")));
        Assert.Equal(.45,rows[1].Number("搜索阻尼上限 (无量纲)"));Assert.Equal("上次实模态精修",rows[1]["精修初值来源"]);
        Assert.Contains("固定",rows[0]["逐阶边界状态"]);Assert.Equal(fit.StopDescription,rows[0]["求解停止原因"]);
    }
    [Fact]
    public async Task InvalidEditedBoundsBlockRunWithoutChangingTheSavedResultOrItsExport()
    {
        var vm=await Prepare();await vm.FitRealModalAsync();var prior=vm.AdvancedModal!.RealModal;
        vm.RealModalBoundRows[1].MaximumDampingPercent="100";
        Assert.False(vm.FitRealModalCommand.CanExecute(null));Assert.Contains("第 2 阶",vm.RealModalSearchError);
        await vm.FitRealModalAsync();Assert.Same(prior,vm.AdvancedModal.RealModal);Assert.True(vm.HasError);
        vm.RealModalBoundRows[1].MaximumDampingPercent="40";Assert.True(vm.FitRealModalCommand.CanExecute(null));
        await vm.FitRealModalAsync(new(true));Assert.Same(prior,vm.AdvancedModal.RealModal);Assert.Equal("40",vm.RealModalBoundRows[1].MaximumDampingPercent);
        Assert.True(await vm.SaveProjectAsync(PathOf("pending.mtproj")));Assert.True(await vm.OpenProjectAsync(PathOf("pending.mtproj")),vm.ErrorMessage);
        Assert.Equal(prior!.Bounds,vm.AdvancedModal!.RealModal!.Bounds);Assert.False(vm.RealModalSettingsPending);
    }
    [Theory][InlineData("version")][InlineData("named-version")][InlineData("bound")][InlineData("stop")][InlineData("missing")]
    public async Task ForgedBoundStateCannotReplaceOpenProject(string change)
    {
        var vm=await Prepare();await vm.FitRealModalAsync();vm.AnalysisVersionName="边界检查";Assert.True(vm.SaveSingleAnalysisVersion());Assert.True(await vm.SaveProjectAsync(PathOf("valid-bounds.mtproj")));
        var root=JsonNode.Parse(await File.ReadAllTextAsync(PathOf("valid-bounds.mtproj")))!;var fit=root["measurements"]![0]!["advancedModal"]!["realModal"]!;
        if(change=="version")root["version"]=36;
        else if(change=="named-version") {root["version"]=36;root["measurements"]![0]!["advancedModal"]!["realModal"]=null;root["measurements"]![0]!["advancedModal"]!["currentResult"]="Original";}
        else if(change=="bound")fit["searchSettings"]!["bounds"]![0]!["maximumDampingRatio"]=1;
        else if(change=="stop")fit["stop"]="Boundary";
        else fit.AsObject().Remove("searchSettings");
        await File.WriteAllTextAsync(PathOf("forged-bounds.mtproj"),root.ToJsonString());var previous=vm.AdvancedModal;
        Assert.False(await vm.OpenProjectAsync(PathOf("forged-bounds.mtproj")));Assert.Same(previous,vm.AdvancedModal);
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
        var b=RealModalFixture.Create(true);var legacy=ModalTesting.Numerics.ModalFitting.RealModalFitter.Fit(b,RealModalBasis.TransferUnitMass);
        var scan=new AdvancedModalResult(b.Input,b.Options,b.Orders,b.Selected,b.UpperResidual,b.LowerResidual,realModal:legacy.Data,currentResult:SingleModalResultKind.RealModal);
        await new ProjectStore().SaveFileAsync(PathOf("v36.mtproj"),RealModalFixture.Project(scan));var vm=await Prepare();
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
