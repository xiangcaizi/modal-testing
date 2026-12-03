using System.Globalization;
using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class CommonCurrentWorkflowTests
{
    [Fact]
    public async Task LocalMethodDoesNotShowAnotherMethodsPendingCandidateNotice()
    {
        var vm = await OpenCombinedMethods(); vm.CommonMethod = vm.CommonMethods[1];
        var candidate = vm.SharedAdvancedRows.First(); candidate.Included = !candidate.Included;
        Assert.True(vm.CommonSelectionPending);
        vm.CommonMethod = vm.CommonMethods[0];
        Assert.False(vm.CommonSelectionPending); Assert.Empty(vm.CommonSelectionNotice);
        Assert.Equal("结果", vm.CommonResultStepLabel);
        vm.CommonMethod = vm.CommonMethods[1];
        Assert.True(vm.CommonSelectionPending); Assert.Equal("结果与精修", vm.CommonResultStepLabel);
        vm.DisposeSignals();
    }
    private async Task<MainWindowViewModel> OpenCombinedMethods()
    {
        var s = SharedProject.Value; var p = MatrixProject.Value;
        var items = s.Measurements.Concat(p.Measurements).ToArray();
        await new ProjectStore().SaveFileAsync(FilePath("methods.mtproj"), new(items, items[0].Definition.Id,
            advancedSharedModal: s.AdvancedSharedModal, polyreference: p.Polyreference));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(FilePath("methods.mtproj")), vm.ErrorMessage);
        return vm;
    }

    [Theory][InlineData(1)][InlineData(2)]
    public async Task SwitchingCommonMethodsLoadsTheirOwnAppliedInputAndBand(int method)
    {
        var vm = await OpenCombinedMethods();
        vm.CommonMethod = vm.CommonMethods[method == 1 ? 2 : 1];
        vm.CommonMethod = vm.CommonMethods[method];
        Assert.False(vm.CommonScanPending, vm.CommonScanNotice);
        var inputIds = method == 1 ? vm.AdvancedSharedModal!.Input.Channels.Select(c => c.Definition.Id)
            : vm.Polyreference!.Scan.Input.Measurements.Select(m => m.Definition.Id);
        Assert.Equal(inputIds.Order(), vm.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).Order());
        Assert.Equal(vm.CommonCurrent!.MinimumHz, double.Parse(vm.SharedMinimum, CultureInfo.InvariantCulture));
        Assert.Equal(vm.CommonCurrent.MaximumHz, double.Parse(vm.SharedMaximum, CultureInfo.InvariantCulture));
        Assert.True(method == 1 ? vm.SharedReferenceConfirmed : vm.MatrixConditionsConfirmed);
        vm.DisposeSignals();
    }

    [Theory][InlineData(1)][InlineData(2)]
    public async Task EachMethodKeepsItsUnfinishedInputAndSearchDrafts(int method)
    {
        var vm = await OpenCombinedMethods(); vm.CommonMethod = vm.CommonMethods[method];
        if (vm.CommonScanPending) Assert.True(vm.RestoreCommonScanSettings());
        var original = vm.CommonCurrent!;
        vm.SharedMinimum = "unfinished-" + method;
        vm.SharedSelections.First(s => s.IsSelected).IsSelected = false;
        var ids = vm.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).Order().ToArray();
        var editor = method == 1 ? vm.SharedSearch : vm.MatrixSearch;
        editor.Rows[0].MaximumHz = "bound-draft"; editor.ContinuePrevious = true;
        vm.CommonMethod = vm.CommonMethods[method == 1 ? 2 : 1];
        Assert.False(vm.CommonScanPending, vm.CommonScanNotice);
        vm.SharedMaximum = "other-draft";
        vm.CommonMethod = vm.CommonMethods[method];
        Assert.Equal("unfinished-" + method, vm.SharedMinimum);
        Assert.Equal(original.MaximumHz, double.Parse(vm.SharedMaximum, CultureInfo.InvariantCulture));
        Assert.Equal(ids, vm.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).Order());
        Assert.Equal("bound-draft", editor.Rows[0].MaximumHz); Assert.True(editor.ContinuePrevious);
        Assert.False(method == 1 ? vm.SharedReferenceConfirmed : vm.MatrixConditionsConfirmed);
        Assert.Equal(original.Modes, vm.CommonModes); Assert.True(vm.CommonScanPending);
        Assert.True(await vm.SaveProjectAsync(FilePath("method-drafts.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(FilePath("method-drafts.mtproj")), vm.ErrorMessage);
        Assert.Equal(method, vm.CommonMethod.Id); Assert.False(vm.CommonScanPending);
        vm.CommonMethod = vm.CommonMethods[method == 1 ? 2 : 1];
        Assert.False(vm.CommonScanPending); Assert.DoesNotContain("draft", vm.SharedMaximum);
        vm.DisposeSignals();
    }

    [Theory][InlineData(1)][InlineData(2)]
    public async Task SelectingTheSameMethodDoesNotDirtyASavedProject(int method)
    {
        var vm = await OpenCombinedMethods(); vm.CommonMethod = vm.CommonMethods[method];
        Assert.True(await vm.SaveProjectAsync(FilePath("unchanged.mtproj")));
        var result = vm.CommonCurrent; vm.CommonMethod = vm.CommonMethods[method];
        Assert.False(vm.IsDirty); Assert.Same(result, vm.CommonCurrent); vm.DisposeSignals();
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task CommonViewerClearsChoicesForAnUncomputedMethodAndNewProject(bool matrix)
    {
        var vm = await Open(matrix); using var viewer = new CommonComparisonModel(vm);
        var original = vm.CommonMethod;
        vm.CommonMethod = vm.CommonMethods[0];
        Assert.Empty(viewer.Cards); Assert.Empty(viewer.Results); Assert.Empty(viewer.Modes); Assert.Null(viewer.SelectedResultKey);
        vm.CommonMethod = original; Assert.NotEmpty(viewer.Cards); Assert.NotEmpty(viewer.Results);
        vm.NewProject(); Assert.Empty(viewer.Cards); Assert.Empty(viewer.Results); Assert.Null(viewer.SelectedResultKey);
        vm.DisposeSignals();
    }

    [Fact]
    public async Task LocalMethodRestoresItsH1SourceAndDoesNotLeakDraftsIntoReopenedProjects()
    {
        var local = SharedModalFixture.Create(spectral: true); var shared = SharedProject.Value;
        var path = FilePath("local-and-shared.mtproj");
        await new ProjectStore().SaveFileAsync(path, new(local.Concat(shared.Measurements), local[0].Definition.Id,
            sharedModal: SharedModalFixture.Exact(local, spectral: true), advancedSharedModal: shared.AdvancedSharedModal));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
        vm.CommonMethod = vm.CommonMethods[0];
        Assert.Equal(MultiModeSource.ImpactSpectra, vm.SharedSource.Kind); Assert.True(vm.SharedReferenceConfirmed);
        Assert.Equal(local.Select(m => m.Definition.Id).Order(), vm.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).Order());
        Assert.Equal(95, double.Parse(vm.SharedMinimum, CultureInfo.InvariantCulture));
        vm.SharedMinimum = "local unfinished";
        vm.CommonMethod = vm.CommonMethods[1];
        Assert.Equal(MultiModeSource.ImportedFrf, vm.SharedSource.Kind); Assert.False(vm.CommonScanPending);
        Assert.True(vm.SharedReferenceConfirmed);
        vm.CommonMethod = vm.CommonMethods[0]; Assert.Equal("local unfinished", vm.SharedMinimum);
        vm.NewProject(); Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
        vm.CommonMethod = vm.CommonMethods[0]; Assert.Equal("95", vm.SharedMinimum);
        vm.DisposeSignals();
    }

    [Fact]
    public async Task SingleViewerAlsoClearsAllChoicesWhenCreatingANewProject()
    {
        var path = FilePath("single-viewer.mtproj");
        await new ProjectStore().SaveFileAsync(path, ModalFocusFixture.Single());
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
        using var viewer = new SingleComparisonModel(vm); Assert.NotEmpty(viewer.Cards);
        vm.NewProject();
        Assert.Empty(viewer.Cards); Assert.Empty(viewer.Results); Assert.Empty(viewer.Modes); Assert.Null(viewer.SelectedResultKey);
        vm.DisposeSignals();
    }
}
