using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0, 1)][InlineData(0, 2)][InlineData(1, 1)][InlineData(1, 2)][InlineData(2, 2)]
    public Task ViewRefinementSelectsSavedResultWithoutChangingPendingSettings(int path, int kind) => OnDispatcher(async () =>
    {
        using var files = new Files();
        var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), path == 0 ? ModalFocusFixture.Single() : ModalFocusFixture.Common(path == 2));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            var command = path == 0 ? kind == 1 ? vm.ViewSingleComplexResultCommand : vm.ViewSingleRealResultCommand :
                kind == 1 ? vm.ViewCommonComplexResultCommand : vm.ViewCommonRealResultCommand;
            Assert.False(command.CanExecute(null));
            if (path == 0 && kind == 1) await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 0) await vm.FitRealModalAsync();
            else if (kind == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 1) await vm.RefineSharedRealAsync();
            else await vm.FitMatrixDynamicsAsync();
            Assert.False(vm.HasError, vm.ErrorMessage);
            Assert.True(command.CanExecute(null));
            Assert.True(path == 0 ? vm.PrepareCurrentDynamicsExport() : vm.PrepareCommonExport());
            Assert.True(await vm.ExportResultsAsync(files.Path("before.csv")), vm.ErrorMessage);
            var row = path == 0 ? kind == 1 ? vm.ComplexBoundRows[0] : vm.RealModalBoundRows[0] :
                path == 2 ? vm.MatrixSearch.Rows[0] : kind == 1 ? vm.SharedSearch.Rows[0] : vm.SharedRealSearch.Rows[0];
            row.MinimumHz = "unfinished";
            if (path == 0) vm.SelectSingleModalResult(SingleModalResultKind.Original);
            else { vm.SelectCommonResult(CommonModalResultKind.Original); vm.CommonWorkflowStep = 1; }
            command.Execute(null);
            Assert.Equal("unfinished", row.MinimumHz);
            if (path == 0)
            {
                Assert.Equal((SingleModalResultKind)kind, vm.SelectedSingleModalResultKind);
                Assert.True(vm.ConsumeSingleModalResultsRequest()); Assert.False(vm.ConsumeSingleModalResultsRequest());
            }
            else
            {
                Assert.Equal((CommonModalResultKind)kind, vm.SelectedCommonResultKind);
                Assert.Equal(2, vm.CommonWorkflowStep);
                Assert.True(vm.ConsumeCommonModalResultsRequest()); Assert.False(vm.ConsumeCommonModalResultsRequest());
            }
            Assert.True(path == 0 ? vm.PrepareCurrentDynamicsExport() : vm.PrepareCommonExport());
            Assert.True(await vm.ExportResultsAsync(files.Path("after.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.Equal(kind, path == 0 ? (int)vm.SelectedSingleModalResultKind! : (int)vm.SelectedCommonResultKind!);
            (path == 0 ? kind == 1 ? vm.ClearSingleRefinementCommand : vm.ClearRealModalCommand : vm.ClearCommonRefinementCommand).Execute(null);
            Assert.False(command.CanExecute(null));
        }
        finally { vm.DisposeSignals(); }
    });

    [Theory][InlineData(false)][InlineData(true)]
    public Task CommonResultNavigationDoesNotFollowAnotherResult(bool matrix) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalFocusFixture.Common(matrix));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            if (matrix) await vm.FitMatrixDynamicsAsync(); else await vm.RefineSharedRealAsync();
            Assert.False(vm.HasError, vm.ErrorMessage);
            vm.ViewCommonRealResultCommand.Execute(null);
            vm.SelectCommonResult(CommonModalResultKind.Original);
            Assert.False(vm.ConsumeCommonModalResultsRequest());
            vm.ViewCommonRealResultCommand.Execute(null);
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            Assert.False(vm.ConsumeCommonModalResultsRequest());
        }
        finally { vm.DisposeSignals(); }
    });
}
