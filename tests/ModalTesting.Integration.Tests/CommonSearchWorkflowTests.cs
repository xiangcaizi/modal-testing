using System.IO;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;
public sealed partial class CommonSearchWorkflowTests : IDisposable
{
    private readonly string directory=Directory.CreateTempSubdirectory("common-search-").FullName;
    private string PathFor(string name)=>Path.Combine(directory,name);
    private static readonly Lazy<ModalProject> Shared=new(()=>
    {
        var items=NoisySharedFixture.Create();var scan=AdvancedModalIdentifier.ScanShared(new(items,new(40,300,4,20),true));
        var fit=AdvancedModalIdentifier.ReconstructShared(scan,NoisySharedFixture.Frequencies.Select(f=>scan.Scan.Poles.MinBy(p=>Math.Abs(p.FrequencyHz-f))!.Key));
        return new(items,items[0].Definition.Id,advancedSharedModal:fit);
    });
    private async Task<MainWindowViewModel> Open(bool matrix)
    {
        await new ProjectStore().SaveFileAsync(PathFor("input.mtproj"),matrix?MatrixDynamicsFixture.Project(MatrixDynamicsFixture.Create()):Shared.Value);
        var vm=new MainWindowViewModel();Assert.True(await vm.OpenProjectAsync(PathFor("input.mtproj")),vm.ErrorMessage);return vm;
    }
    private static Task Fit(MainWindowViewModel vm,bool matrix)=>matrix?vm.FitMatrixDynamicsAsync():vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
    [Theory][InlineData(false)][InlineData(true)]
    public async Task BoundsDraftResultSaveContinuationAndBilingualExportStayConsistent(bool matrix)
    {
        var vm=await Open(matrix);var editor=matrix?vm.MatrixSearch:vm.SharedSearch;
        Assert.False(editor.CanContinue);Assert.Equal(vm.CommonModes.Count,editor.Rows.Count);
        var first=editor.Rows[0];first.MinimumHz=first.MaximumHz=matrix?"27.25":"70";
        first.MinimumDampingPercent=first.MaximumDampingPercent=matrix?"1.2":"2";
        await Fit(vm,matrix);Assert.False(vm.HasError,vm.ErrorMessage);Assert.True(editor.CanContinue);
        var applied=vm.CommonCurrent!;var bound=applied.Search!.Boundaries.Single(b=>b.PoleKey==first.PoleKey);
        Assert.Equal(ModalBoundState.Fixed,bound.FrequencyState);Assert.Equal(ModalBoundState.Fixed,bound.DampingState);
        Assert.Contains("固定",vm.CommonAppliedSearch);Assert.DoesNotContain("第 1 阶",vm.CommonBoundaryNotice);
        first.MinimumHz="bad";
        Assert.False((matrix?vm.FitMatrixDynamicsCommand:vm.RefineSharedEqualCommand).CanExecute(null));
        Assert.Same(applied,vm.CommonCurrent);Assert.True(vm.PrepareCommonExport());
        Assert.True(await vm.ExportResultsAsync(PathFor("zh.csv")),vm.ErrorMessage);
        var row=ExportCsv.Read(await File.ReadAllTextAsync(PathFor("zh.csv"))).Single(r=>r["模态标识"]==first.PoleKey);
        Assert.Equal(bound.FrequencyHz,row.Number("频率下限 Hz"));Assert.Equal("固定",row["频率边界状态"]);
        Assert.Equal("原重构",row["精修初值"]);Assert.Equal(applied.Algorithm,row["算法"]);
        Assert.True(await vm.SaveProjectAsync(PathFor("saved.mtproj")),vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathFor("saved.mtproj")),vm.ErrorMessage);
        editor=matrix?vm.MatrixSearch:vm.SharedSearch;Assert.Empty(editor.Error);Assert.Equal(applied.Modes,vm.CommonModes);
        Assert.Equal(bound.Bounds,editor.Read().Bounds.Single(b=>b.PoleKey==first.PoleKey));
        editor.ContinuePrevious=true;await Fit(vm,matrix);Assert.False(vm.HasError,vm.ErrorMessage);
        var next=vm.CommonCurrent!;Assert.Equal("previous",next.Search!.SeedSource);
        Assert.True(next.Search.FinalError<=applied.Search.FinalError*(1+1e-8)+1e-12);
        Assert.True(vm.PrepareCommonExport());vm.EnglishDynamicsTable=true;
        Assert.True(await vm.ExportResultsAsync(PathFor("en.csv")),vm.ErrorMessage);
        row=ExportCsv.Read(await File.ReadAllTextAsync(PathFor("en.csv"))).First();Assert.Equal("previous",row["seed_source"]);
        Assert.True(await vm.SaveProjectAsync(PathFor("continued.mtproj")),vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathFor("continued.mtproj")),vm.ErrorMessage);
        Assert.True((matrix?vm.MatrixSearch:vm.SharedSearch).ContinuePrevious);
        Assert.Equal(next.Modes,vm.CommonModes);vm.ClearCommonRefinementCommand.Execute(null);
        Assert.False((matrix?vm.MatrixSearch:vm.SharedSearch).CanContinue);Assert.False((matrix?vm.MatrixSearch:vm.SharedSearch).ContinuePrevious);
        Assert.Equal(CommonModalResultKind.Original,vm.CommonCurrent!.Kind);
    }
    [Theory][InlineData(false)][InlineData(true)]
    public async Task OldFormatCannotHideNewBoundsIncludingNamedVersions(bool matrix)
    {
        var vm=await Open(matrix);await Fit(vm,matrix);Assert.False(vm.HasError,vm.ErrorMessage);
        vm.AnalysisVersionName="共同搜索范围";Assert.True(vm.SaveAnalysisVersion(),vm.ErrorMessage);
        Assert.True(await vm.SaveProjectAsync(PathFor("version.mtproj")),vm.ErrorMessage);
        var json=JsonNode.Parse(await File.ReadAllTextAsync(PathFor("version.mtproj")))!;
        Assert.Equal(ProjectStore.FormatVersion,json["version"]!.GetValue<int>());json["version"]=39;
        json["workbench"]!["singleAnalysis"] = null;
        await File.WriteAllTextAsync(PathFor("old.mtproj"),json.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(()=>new ProjectStore().ReadFileAsync(PathFor("old.mtproj")));
        json[matrix?"polyreference":"advancedSharedModal"]=null;
        await File.WriteAllTextAsync(PathFor("old.mtproj"),json.ToJsonString());
        var e=await Assert.ThrowsAsync<FormatException>(()=>new ProjectStore().ReadFileAsync(PathFor("old.mtproj")));
        Assert.Contains(matrix?"43":"40",e.Message);
    }
    [Fact]
    public async Task ApplyingInvalidDefaultsKeepsRowsAndReportsError()
    {
        var vm=await Open(false);var editor=vm.SharedSearch;var rows=editor.Rows;
        editor.MinimumDampingPercent="30";editor.MaximumDampingPercent="2";editor.ApplyDefaults();
        Assert.Same(rows,editor.Rows);Assert.NotEmpty(editor.Error);Assert.False(vm.RefineSharedEqualCommand.CanExecute(null));
        editor.MinimumDampingPercent="0.01";editor.MaximumDampingPercent="19.9";editor.ApplyDefaults();
        Assert.Empty(editor.Error);Assert.True(vm.RefineSharedEqualCommand.CanExecute(null));
    }
    public void Dispose()=>Directory.Delete(directory,true);
}
