using System.IO;
using ModalTesting.TestSupport;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Storage.Exports;
namespace ModalTesting.Integration.Tests;
public sealed partial class RealModalWorkflowTests
{
    [Fact]
    public async Task ComplexBoundsContinuationSurviveProjectAndNamedVersionAndChineseExport()
    {
        var vm=await Prepare();vm.ComplexMaximumDampingPercent="40";vm.ApplyComplexDefaults();
        vm.ComplexBoundRows[0].MinimumHz="27.25";vm.ComplexBoundRows[0].MaximumHz="27.25";
        await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);Assert.False(vm.HasError,vm.ErrorMessage);
        var first=vm.AdvancedModal!.Refinement!;Assert.False(vm.ComplexSettingsPending);
        vm.SelectedComplexSeedSource=vm.ComplexSeedSources.Single(s=>s.Kind==ComplexModalSeedSource.PreviousComplex);vm.ComplexBoundRows[1].MaximumDampingPercent="45";
        await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);Assert.False(vm.HasError,vm.ErrorMessage);
        var data=vm.AdvancedModal!.Refinement!.Data;Assert.Equal(first.Data.Poles[0].FrequencyHz,data.Seeds![0].FrequencyHz);Assert.Equal(.45,data.SearchSettings!.Bounds[1].MaximumDampingRatio);
        vm.AnalysisVersionName="可配置复数精修";Assert.True(vm.SaveSingleAnalysisVersion());Assert.True(await vm.SaveProjectAsync(PathOf("complex.mtproj")));Assert.True(await vm.OpenProjectAsync(PathOf("complex.mtproj")),vm.ErrorMessage);
        Assert.Equal(JsonSerializer.Serialize(data),JsonSerializer.Serialize(vm.AdvancedModal!.Refinement!.Data));Assert.Equal(JsonSerializer.Serialize(data),JsonSerializer.Serialize(vm.VersionA!.Single!.Refinement!.Data));Assert.False(vm.ComplexSettingsPending);
        Assert.True(vm.PrepareCurrentDynamicsExport());Assert.True(await vm.ExportResultsAsync(PathOf("复数参数.csv")),vm.ErrorMessage);
        var rows=ModalTesting.TestSupport.ExportCsv.Read(await File.ReadAllTextAsync(PathOf("复数参数.csv")));
        Assert.Equal(.45,rows[1].Number("搜索阻尼上限 (无量纲)"));Assert.Equal("上次复数精修",rows[1]["精修初值来源"]);Assert.Contains("固定",rows[0]["逐阶边界状态"]);
    }
    [Theory][InlineData(true)][InlineData(false)]
    public async Task RemovingEitherRefinementPreservesTheOtherResultDraftAndNamedVersion(bool removeReal)
    {
        var vm=await Prepare();await vm.FitRealModalAsync();await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        var real=JsonSerializer.Serialize(vm.AdvancedModal!.RealModal!.Data);var complex=JsonSerializer.Serialize(vm.AdvancedModal.Refinement!.Data);
        vm.AnalysisVersionName="保留两种精修";Assert.True(vm.SaveSingleAnalysisVersion());
        vm.ComplexBoundRows[1].MaximumDampingPercent="40";vm.RealModalBoundRows[1].MaximumDampingPercent="45";
        Assert.True(vm.SelectSingleModalResult(removeReal?SingleModalResultKind.RealModal:SingleModalResultKind.ComplexRefinement));
        (removeReal?vm.ClearRealModalCommand:vm.ClearSingleRefinementCommand).Execute(null);
        Assert.Equal(SingleModalResultKind.Original,vm.AdvancedModal!.CurrentResult);
        Assert.Equal(!removeReal,vm.HasRealModal);Assert.Equal(removeReal,vm.HasSingleRefinement);
        if(removeReal){Assert.Equal(complex,JsonSerializer.Serialize(vm.AdvancedModal.Refinement!.Data));Assert.Equal("40",vm.ComplexBoundRows[1].MaximumDampingPercent);}
        else{Assert.Equal(real,JsonSerializer.Serialize(vm.AdvancedModal.RealModal!.Data));Assert.Equal("45",vm.RealModalBoundRows[1].MaximumDampingPercent);}
        Assert.NotNull(vm.VersionA!.Single!.RealModal);Assert.NotNull(vm.VersionA.Single.Refinement);
        Assert.True(await vm.SaveProjectAsync(PathOf("removed.mtproj")));Assert.True(await vm.OpenProjectAsync(PathOf("removed.mtproj")));
        Assert.Equal(!removeReal,vm.HasRealModal);Assert.Equal(removeReal,vm.HasSingleRefinement);
    }
    [Theory][InlineData("version")][InlineData("bounds")][InlineData("missing")][InlineData("stop")][InlineData("seed")]
    public async Task InvalidComplexBoundsCannotReplaceCurrentProject(string kind)
    {
        var vm=await Prepare();await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);Assert.True(await vm.SaveProjectAsync(PathOf("valid-complex.mtproj")));
        var root=JsonNode.Parse(await File.ReadAllTextAsync(PathOf("valid-complex.mtproj")))!;var fit=root["measurements"]![0]!["advancedModal"]!["refinement"]!;
        if(kind=="version")root["version"]=37;
        else if(kind=="bounds")fit["searchSettings"]!["bounds"]![0]!["maximumDampingRatio"]=1;
        else if(kind=="missing")fit.AsObject().Remove("searchSettings");
        else if(kind=="seed")fit["seeds"]![0]!["poleKey"]="wrong";
        else fit["stop"]="Boundary";
        await File.WriteAllTextAsync(PathOf("invalid-complex.mtproj"),root.ToJsonString());var prior=vm.AdvancedModal;
        Assert.False(await vm.OpenProjectAsync(PathOf("invalid-complex.mtproj")));Assert.Same(prior,vm.AdvancedModal);
    }
}
