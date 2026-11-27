using System.IO;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;
public sealed class SharedRefinementWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-refinement-").FullName;
    private string FilePath => Path.Combine(directory, "test.mtproj");
    private async Task<MainWindowViewModel> Prepare()
    {
        var items = NoisySharedFixture.Create();
        await new ProjectStore().SaveFileAsync(FilePath, new(items, items[0].Definition.Id));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(FilePath), vm.ErrorMessage);
        vm.UseSharedAdvanced = true; vm.SharedReferenceConfirmed = true; vm.SharedHighOrder = "20";
        await vm.ScanSharedAdvancedAsync(); vm.SuggestSharedAdvancedCommand.Execute(null); await vm.ReconstructSharedAdvancedAsync();
        Assert.False(vm.HasError, vm.ErrorMessage); return vm;
    }
    [Fact]
    public async Task RefineCompareExportSaveVersionAndReopenWithoutRefitting()
    {
        var vm = await Prepare(); var original = vm.AdvancedSharedModal!;
        vm.SelectedExportSource = vm.ExportSources.Single(s => s.Kind == ExportSource.SignalH1);
        var h1Path = Path.Combine(directory, "h1-quality.csv");
        Assert.True(await vm.ExportResultsAsync(h1Path), vm.ErrorMessage);
        var h1Csv = await File.ReadAllTextAsync(h1Path); Assert.Contains("estimated_effective_averages", h1Csv); Assert.Contains("h1_accelerance_variance_si", h1Csv);
        Assert.True(vm.RefineSharedEqualCommand.CanExecute(null)); Assert.False(vm.RefineSharedNoiseCommand.CanExecute(null));
        Assert.Contains("有效平均数", vm.SharedNoiseEvidence); vm.SharedNoiseAssumptionsConfirmed = true;
        Assert.True(vm.RefineSharedNoiseCommand.CanExecute(null));
        await vm.RefineSharedAsync(SharedRefinementWeighting.H1OutputNoise); Assert.False(vm.HasError, vm.ErrorMessage);
        var r = vm.AdvancedSharedModal!.Refinement!; Assert.NotNull(r); Assert.Same(original.Scan, vm.AdvancedSharedModal.Scan);
        Assert.Equal(4, vm.SharedRefinementRows.Count); Assert.Equal(2, vm.SharedRefinementErrors.Count);
        Assert.Contains(vm.SharedAdvancedFitPlot!.Series, s => s.Title == "精修"); vm.SharedCurve = "相位"; vm.SetSharedCursor(145);
        Assert.Contains("精修", vm.SharedCursorSummary);
        vm.AnalysisVersionName = "加权精修"; Assert.True(vm.SaveAnalysisVersion(), vm.ErrorMessage);
        Assert.Equal(r.Data.Poles.Select(p => p.FrequencyHz), vm.VersionAModes.Select(p => p.FrequencyHz));
        foreach (var content in new[] { ExportContent.RefinementParameters, ExportContent.RefinementComparison })
        {
            var path = Path.Combine(directory, content + ".csv");
            Assert.True(await vm.ExportAnalysisVersionAsync(path, content), vm.ErrorMessage);
            var csv = await File.ReadAllTextAsync(path); Assert.Contains(SharedModalRefinement.SharedBoundedAlgorithm, csv); Assert.Contains("H1OutputNoise", csv);
        }
        Assert.True(await vm.SaveProjectAsync(FilePath), vm.ErrorMessage);
        var copy = new MainWindowViewModel(); Assert.True(await copy.OpenProjectAsync(FilePath), copy.ErrorMessage);
        Assert.NotNull(copy.AdvancedSharedModal!.Refinement); Assert.False(copy.IsDirty);
        Assert.Equal(r.Data.Poles, copy.AdvancedSharedModal.Refinement!.Data.Poles);
        Assert.Equal(r.Samples[0], copy.AdvancedSharedModal.Refinement.Samples[0]); Assert.Equal(r.AfterWeightedError, copy.AdvancedSharedModal.Refinement.AfterWeightedError);
        var snapshot = copy.CaptureProject(); var version = Assert.Single(snapshot.AnalysisVersions);
        var renamed = snapshot.Measurements.Select(m => new Measurement(new(m.Definition.Id, m.Definition.Name + " 新名称", m.Definition.Response, m.Definition.Excitation), m.Data));
        Assert.NotNull(ProjectStore.MaterializeVersion(version, renamed).AdvancedSharedModal!.Refinement);
        var before = copy.AdvancedSharedModal; await copy.RefineSharedAsync(SharedRefinementWeighting.H1OutputNoise, new(true));
        Assert.Same(before, copy.AdvancedSharedModal); Assert.False(copy.IsDirty);
        copy.SharedNoiseAssumptionsConfirmed = false; await copy.RefineSharedAsync(SharedRefinementWeighting.H1OutputNoise);
        Assert.Same(before, copy.AdvancedSharedModal); Assert.False(copy.IsDirty); Assert.Contains("核对", copy.ErrorMessage);
        await copy.AssessSharedConsistencyAsync(); Assert.NotNull(copy.AdvancedSharedModal!.Refinement);
        copy.ClearSharedRefinementCommand.Execute(null); Assert.Null(copy.AdvancedSharedModal!.Refinement); Assert.NotNull(copy.AnalysisVersions[0].Snapshot.AdvancedSharedModal!.Refinement);
    }
    [Theory]
    [InlineData("version")]
    [InlineData("algorithm")]
    [InlineData("confirmation")]
    [InlineData("pole")]
    [InlineData("channel")]
    [InlineData("residue")]
    [InlineData("null_pole")]
    public async Task CorruptedRefinementCannotSilentlyReplaceResult(string mutation)
    {
        var vm = await Prepare(); vm.SharedNoiseAssumptionsConfirmed = true; await vm.RefineSharedAsync(SharedRefinementWeighting.H1OutputNoise);
        Assert.True(await vm.SaveProjectAsync(FilePath), vm.ErrorMessage);
        var root = JsonNode.Parse(await File.ReadAllTextAsync(FilePath))!; var r = root["advancedSharedModal"]!["refinement"]!;
        switch (mutation)
        {
            case "version": root["version"] = 25; break;
            case "algorithm": r["algorithm"] = "unknown"; break;
            case "confirmation": r["assumptionsConfirmed"] = false; break;
            case "pole": r["poles"]![0]!["frequencyHz"] = 399; break;
            case "channel": r["channels"]![0]!["measurementId"] = Guid.NewGuid(); break;
            case "residue": r["channels"]![0]!["residues"]![0]!["real"] = 1e8; break;
            case "null_pole": r["poles"]![0] = null; break;
        }
        await File.WriteAllTextAsync(FilePath, root.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(() => new ProjectStore().ReadFileAsync(FilePath));
    }
    public void Dispose() => Directory.Delete(directory, true);
}
