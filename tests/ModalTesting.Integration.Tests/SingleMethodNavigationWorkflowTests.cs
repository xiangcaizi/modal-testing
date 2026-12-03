using System.IO;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class UnifiedAnalysisWorkflowTests
{
    [Fact]
    public async Task SingleMethodsKeepSeparateDraftsAndRestoreAppliedBandsOnFirstVisit()
    {
        var vm = await Open(ModalFocusFixture.Single()); var applied = vm.AdvancedModal!;
        vm.AnalysisMinimum = "advanced draft";
        vm.AnalysisMethod = vm.AnalysisMethods[0];
        Assert.Equal("advanced draft", vm.AnalysisMinimum);
        vm.AnalysisMinimum = "55"; vm.AnalysisMaximum = "90";
        await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        vm.AnalysisMethod = vm.AnalysisMethods[1];
        Assert.Equal("55", vm.AnalysisMinimum);
        vm.AnalysisMinimum = "125"; vm.AnalysisMaximum = "180"; vm.AnalysisSeeds = "145,152";
        await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        vm.AnalysisMinimum = "joint draft";
        vm.AnalysisMethod = vm.AnalysisMethods[0]; Assert.Equal("55", vm.AnalysisMinimum); Assert.Equal("90", vm.AnalysisMaximum);
        vm.AnalysisMinimum = "single draft";
        vm.AnalysisMethod = vm.AnalysisMethods[2]; Assert.Equal("advanced draft", vm.AnalysisMinimum); Assert.Same(applied, vm.AdvancedModal);
        var id = vm.CurrentMeasurement!.Id; vm.AddMeasurement();
        vm.AnalysisMinimum = "other item";
        vm.SelectedMeasurement = vm.Measurements.Single(m => m.Id == id);
        Assert.Equal("advanced draft", vm.AnalysisMinimum);
        vm.AnalysisMethod = vm.AnalysisMethods[1]; Assert.Equal("joint draft", vm.AnalysisMinimum); Assert.Equal("145, 152", vm.AnalysisSeeds);
        vm.AnalysisMethod = vm.AnalysisMethods[0]; Assert.Equal("single draft", vm.AnalysisMinimum);
        vm.DisposeSignals();
    }

    [Theory][InlineData(0)][InlineData(1)][InlineData(2)]
    public async Task ReopeningAllThreeResultsShowsSavedMethodAndExportsSameParameters(int method)
    {
        var vm = await Open(ModalFocusFixture.Single());
        vm.AnalysisMethod = vm.AnalysisMethods[0]; vm.AnalysisMinimum = "55"; vm.AnalysisMaximum = "90";
        await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        vm.AnalysisMethod = vm.AnalysisMethods[1]; vm.AnalysisMinimum = "125"; vm.AnalysisMaximum = "180"; vm.AnalysisSeeds = "145,152";
        await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        vm.AnalysisMethod = vm.AnalysisMethods[method];
        using var viewer = new SingleComparisonModel(vm);
        var modes = viewer.Modes.Select(m => m.FrequencyHz).ToArray();
        Assert.True(viewer.PrepareExport()); var before = Path.Combine(directory, "before.csv");
        Assert.True(await vm.ExportResultsAsync(before), vm.ErrorMessage);
        vm.SelectedTab = 2; vm.AnalysisMinimum = "not submitted";
        Assert.True(await vm.SaveProjectAsync(ProjectPath), vm.ErrorMessage);
        var copy = new MainWindowViewModel(); Assert.True(await copy.OpenProjectAsync(ProjectPath), copy.ErrorMessage);
        using var reopened = new SingleComparisonModel(copy);
        Assert.Equal(method, (int)copy.AnalysisMethod.Kind); Assert.Equal(2, copy.SelectedTab);
        Assert.Equal(modes, reopened.Modes.Select(m => m.FrequencyHz)); Assert.NotEqual("not submitted", copy.AnalysisMinimum);
        Assert.True(reopened.PrepareExport()); var after = Path.Combine(directory, "after.csv");
        Assert.True(await copy.ExportResultsAsync(after), copy.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(before), await File.ReadAllTextAsync(after));
        Assert.True(await copy.SaveProjectAsync(ProjectPath)); copy.AnalysisMethod = copy.AnalysisMethods[method]; Assert.False(copy.IsDirty);
        copy.AnalysisMethod = copy.AnalysisMethods[(method + 1) % 3]; Assert.True(copy.IsDirty);
        vm.DisposeSignals(); copy.DisposeSignals();
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task SavedPerMeasurementNavigationKeepsUncomputedMethodAndLegacyH1(bool spectral)
    {
        var items = SharedModalFixture.Create(modes: 2, spectral: spectral);
        var vm = await Open(new(items, items[0].Definition.Id)); var first = vm.CurrentMeasurement!.Id;
        vm.AnalysisSource = vm.MultiSources[spectral ? 1 : 0]; vm.AnalysisMethod = vm.AnalysisMethods[1];
        vm.AnalysisMinimum = "95"; vm.AnalysisMaximum = "205"; vm.AnalysisSeeds = "120,175";
        await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        var second = vm.Measurements[1]; vm.SelectedMeasurement = second;
        vm.AnalysisMethod = vm.AnalysisMethods[2]; Assert.False(vm.HasAnalysisResult);
        Assert.True(await vm.SaveProjectAsync(ProjectPath), vm.ErrorMessage);
        var copy = new MainWindowViewModel(); Assert.True(await copy.OpenProjectAsync(ProjectPath), copy.ErrorMessage);
        Assert.Equal(second.Id, copy.SelectedMeasurement!.Id); Assert.True(copy.IsAdvancedAnalysis); Assert.False(copy.HasAnalysisResult);
        copy.SelectedMeasurement = copy.Measurements.Single(m => m.Id == first);
        Assert.Equal(AnalysisFitKind.Joint, copy.AnalysisMethod.Kind); Assert.Equal(spectral ? MultiModeSource.ImpactSpectra : MultiModeSource.ImportedFrf, copy.AnalysisSource.Kind);
        Assert.Equal("95", copy.AnalysisMinimum); Assert.Equal(2, copy.AnalysisRows.Count);
        copy.ClearAnalysisCommand.Execute(null); Assert.True(await copy.SaveProjectAsync(ProjectPath));
        Assert.True(await copy.OpenProjectAsync(ProjectPath)); Assert.Equal(AnalysisFitKind.Joint, copy.AnalysisMethod.Kind); Assert.Empty(copy.AnalysisRows);
        Assert.True(copy.DeleteCurrentMeasurement(_ => true)); Assert.True(await copy.SaveProjectAsync(ProjectPath)); Assert.True(await copy.OpenProjectAsync(ProjectPath));
        copy.NewProject(); Assert.Equal(AnalysisFitKind.Single, copy.AnalysisMethod.Kind);
        vm.DisposeSignals(); copy.DisposeSignals();
    }

    [Fact]
    public async Task MissingLegacySourceRestoresAVisibleChoiceWithoutSelectingAnotherMethodsResult()
    {
        var source = ModalFocusFixture.Single();
        var state = new ModalTesting.Core.Signals.ProjectWorkbenchState(true, 2, 0, null, [], [],
            singleAnalysis: [new(source.SelectedMeasurementId, MultiModeSource.ImpactSpectra, 0)]);
        var vm = await Open(new(source.Measurements, source.SelectedMeasurementId, workbench: state));
        Assert.Contains(vm.AnalysisSource, vm.AnalysisSources); Assert.Equal(MultiModeSource.ImportedFrf, vm.AnalysisSource.Kind);
        Assert.Equal(AnalysisFitKind.Single, vm.AnalysisMethod.Kind); Assert.False(vm.HasAnalysisResult);
        Assert.NotNull(vm.AdvancedModal); Assert.False(vm.IsDirty); vm.DisposeSignals();
    }

    [Fact]
    public async Task OlderProjectsUseExistingDefaultAndSaveAsNewFormat()
    {
        var vm = await Open(ModalFocusFixture.Single()); vm.AnalysisMethod = vm.AnalysisMethods[0];
        Assert.True(await vm.SaveProjectAsync(ProjectPath));
        var json = JsonNode.Parse(await File.ReadAllTextAsync(ProjectPath))!;
        json["version"] = 41; json["workbench"]!["singleAnalysis"] = null;
        await File.WriteAllTextAsync(ProjectPath, json.ToJsonString());
        Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        Assert.True(vm.IsAdvancedAnalysis); Assert.True(vm.ProjectRequiresSaveAs);
        vm.DisposeSignals();
    }
}

public sealed partial class CommonSearchWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task CommonUncomputedMethodIsAlsoRestoredWithoutReplacingStoredResults(bool matrix)
    {
        var vm = await Open(matrix); var applied = vm.CommonCurrent!; var method = vm.CommonMethod;
        vm.CommonMethod = vm.CommonMethods[0]; Assert.Null(vm.CommonCurrent); Assert.False(vm.HasSharedModal);
        var path = PathFor("empty-selected-method.mtproj"); Assert.True(await vm.SaveProjectAsync(path));
        Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage); Assert.Equal(0, vm.CommonMethod.Id);
        Assert.Null(vm.CommonCurrent); Assert.False(vm.HasSharedModal);
        vm.CommonMethod = method; Assert.Equal(applied.Modes, vm.CommonCurrent!.Modes); vm.DisposeSignals();
    }
}
