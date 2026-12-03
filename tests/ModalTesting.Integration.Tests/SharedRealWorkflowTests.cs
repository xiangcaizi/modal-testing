using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed class SharedRealWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("shared-real-").FullName;
    private string PathFor(string name) => Path.Combine(directory, name);
    private async Task<MainWindowViewModel> Open(bool driving = true)
    {
        await new ProjectStore().SaveFileAsync(PathFor("input.mtproj"), SharedRealFixture.Project(SharedRealFixture.Create(driving, signed: true)));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(PathFor("input.mtproj")), vm.ErrorMessage);
        return vm;
    }
    [Theory] [InlineData(true)] [InlineData(false)]
    public async Task OneTableContainsParametersComponentsAndSignedTransferEquivalents(bool driving)
    {
        var vm = await Open(driving); Assert.True(vm.RefineSharedRealCommand.CanExecute(null));
        await vm.RefineSharedRealAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Equal(CommonModalResultKind.RealModal, vm.SelectedCommonResultKind);
        Assert.Equal("共同实模态精修", vm.SelectedCommonResult.Label);
        var model = vm.CommonCurrent!; Assert.True(model.IsSingleReferenceReal);
        Assert.True(vm.PrepareCommonExport()); Assert.Equal("共同实模态精修", vm.SelectedCommonExportResult.Label);
        Assert.True(await vm.ExportResultsAsync(PathFor("parameters.csv")), vm.ErrorMessage);
        var rows = ExportCsv.Read(await File.ReadAllTextAsync(PathFor("parameters.csv")));
        Assert.Equal(model.Modes.Count, rows.Count);
        foreach (var row in rows)
        {
            var mode = model.Modes[(int)row.Number("模态序号") - 1];
            Assert.Equal(mode.FrequencyHz, row.Number("频率 Hz")); Assert.Equal(mode.DampingRatio, row.Number("阻尼比"));
            Assert.Equal(mode.Normalization, row["归一化说明"]);
            if (driving) Assert.Equal(mode.MassKg, row.Number("测点等效质量 kg"));
            else Assert.Equal("", row["测点等效质量 kg"]);
            foreach (var component in model.Components.Where(c => c.Number == mode.Number)) Assert.Equal(component.Real, row.Number("振型分量 φ · " + component.Response));
            foreach (var c in model.Channels)
            {
                var a = c.Contributions.Single(v => v.Number == mode.Number).RealCoefficient!.Value;
                Assert.Equal(a, row.Number("实贡献 1/kg · " + c.Name));
                Assert.Equal(1 / a, row.Number("传递等效质量 kg · " + c.Name));
            }
        }
        vm.AnalysisVersionName = "共同实模态"; Assert.True(vm.SaveAnalysisVersion(), vm.ErrorMessage);
        Assert.True(await vm.SaveProjectAsync(PathFor("saved.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathFor("saved.mtproj")), vm.ErrorMessage);
        Assert.Equal(model.Modes, vm.CommonModes); Assert.Equal(model.Components, vm.CommonCurrent!.Components);
        Assert.True(vm.SharedRealSearch.CanContinue); Assert.Equal(CommonModalResultKind.RealModal, vm.SelectedCommonResultKind);
        Assert.True(vm.PrepareCommonExport()); vm.EnglishDynamicsTable = true;
        Assert.True(await vm.ExportResultsAsync(PathFor("english.csv")), vm.ErrorMessage);
        var en = ExportCsv.Read(await File.ReadAllTextAsync(PathFor("english.csv")));
        Assert.Equal(rows[0].Number("频率 Hz"), en[0].Number("frequency_hz"));
        var json = JsonNode.Parse(await File.ReadAllTextAsync(PathFor("saved.mtproj")))!;
        Assert.Equal(ProjectStore.FormatVersion, json["version"]!.GetValue<int>()); json["version"] = 40;
        json["workbench"]!["singleAnalysis"] = null;
        await File.WriteAllTextAsync(PathFor("bad.mtproj"), json.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(() => new ProjectStore().ReadFileAsync(PathFor("bad.mtproj")));
        json["advancedSharedModal"] = null;
        await File.WriteAllTextAsync(PathFor("bad-history.mtproj"), json.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(() => new ProjectStore().ReadFileAsync(PathFor("bad-history.mtproj")));
    }
    [Fact]
    public async Task BothRefinementsKeepIndependentDraftsResultsAndRemoval()
    {
        var vm = await Open(); await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
        Assert.False(vm.HasError, vm.ErrorMessage); var complex = vm.AdvancedSharedModal!.Refinement!.Data;
        vm.SharedSearch.Rows[0].MinimumHz = "20.123456789";
        await vm.RefineSharedRealAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Equal(JsonSerializer.Serialize(complex), JsonSerializer.Serialize(vm.AdvancedSharedModal!.Refinement!.Data));
        Assert.Equal("20.123456789", vm.SharedSearch.Rows[0].MinimumHz);
        var real = vm.AdvancedSharedModal.RealRefinement!.Data;
        Assert.True(vm.SelectCommonResult(CommonModalResultKind.Original));
        Assert.False(vm.ClearCommonRefinementCommand.CanExecute(null));
        vm.ClearCommonRefinementCommand.Execute(null);
        Assert.Equal(JsonSerializer.Serialize(real), JsonSerializer.Serialize(vm.AdvancedSharedModal.RealRefinement!.Data));
        Assert.Equal(JsonSerializer.Serialize(complex), JsonSerializer.Serialize(vm.AdvancedSharedModal.Refinement!.Data));
        Assert.True(vm.SelectCommonResult(CommonModalResultKind.RealModal));
        vm.SharedRealSearch.Rows[0].MinimumHz = "invalid";
        Assert.False(vm.RefineSharedRealCommand.CanExecute(null)); Assert.True(vm.SharedRealSearch.SettingsPending);
        Assert.Equal(JsonSerializer.Serialize(real), JsonSerializer.Serialize(vm.AdvancedSharedModal.RealRefinement.Data)); Assert.True(vm.SharedRealSearch.RestoreApplied());
        vm.SharedRealSearch.ContinuePrevious = true;
        await vm.RefineSharedRealAsync(); Assert.False(vm.HasError, vm.ErrorMessage); Assert.Equal("previous", vm.CommonCurrent!.Search!.SeedSource);
        var continued = vm.AdvancedSharedModal.RealRefinement!.Data;
        await vm.RefineSharedRealAsync(token: new CancellationToken(true)); Assert.Equal(JsonSerializer.Serialize(continued), JsonSerializer.Serialize(vm.AdvancedSharedModal.RealRefinement.Data));
        vm.ClearSharedRefinementCommand.Execute(null);
        Assert.Null(vm.AdvancedSharedModal.Refinement); Assert.NotNull(vm.AdvancedSharedModal.RealRefinement);
        Assert.Equal(CommonModalResultKind.RealModal, vm.CommonCurrent!.Kind);
        await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Equal(JsonSerializer.Serialize(continued), JsonSerializer.Serialize(vm.AdvancedSharedModal.RealRefinement.Data));
        Assert.True(vm.PrepareCommonExport()); Assert.True(await vm.ExportResultsAsync(PathFor("complex.csv")), vm.ErrorMessage);
        var rows = ExportCsv.Read(await File.ReadAllTextAsync(PathFor("complex.csv")));
        Assert.Contains("没有实模态", rows[0]["参数说明"]);
        foreach (var c in vm.CommonCurrent!.Components.Where(c => c.Number == 1))
        { Assert.Equal(c.Real, rows[0].Number("振型实部 φ · " + c.Response)); Assert.Equal(c.Imaginary, rows[0].Number("振型虚部 φ · " + c.Response)); }
        vm.SelectCommonResult(CommonModalResultKind.RealModal); vm.SharedNoiseAssumptionsConfirmed = true;
        vm.ClearCommonRefinementCommand.Execute(null);
        Assert.True(vm.SharedNoiseAssumptionsConfirmed);
        Assert.Null(vm.AdvancedSharedModal.RealRefinement); Assert.NotNull(vm.AdvancedSharedModal.Refinement);
        Assert.Equal(CommonModalResultKind.Original, vm.CommonCurrent!.Kind);
        Assert.False(vm.SharedRealSearch.CanContinue);
    }
    public void Dispose() => Directory.Delete(directory, true);
}
