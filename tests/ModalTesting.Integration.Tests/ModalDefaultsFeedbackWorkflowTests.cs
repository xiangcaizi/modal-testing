using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0, false)][InlineData(0, true)][InlineData(1, false)][InlineData(1, true)][InlineData(2, true)]
    public Task InvalidBatchBoundsRecoverLocallyWithoutChangingComputedResults(int path, bool real) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        var window = new Window { Width = 520, Height = 650, Left = -10000, Top = -10000,
            WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(path));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            Assert.True(path == 0 ? vm.PrepareCurrentDynamicsExport() : vm.PrepareCommonExport());
            Assert.True(await vm.ExportResultsAsync(files.Path("before.csv")), vm.ErrorMessage);
            var common = path == 2 ? vm.MatrixSearch : real ? vm.SharedRealSearch : vm.SharedSearch;
            UserControl panel = path == 0 ? real ? new RealModalPanel() : new ComplexModalSettingsPanel() : new CommonSearchPanel();
            panel.DataContext = path == 0 ? vm : common;
            window.Content = new ScrollViewer { Content = panel }; window.Show(); await Idle();
            var batch = RefinementVisuals(panel).OfType<Expander>().Single(e => Equals(e.Header, "批量设置范围"));
            batch.IsExpanded = true; await Idle();
            var high = RefinementVisuals(batch).OfType<TextBox>().Single(b => BindingOperations.GetBinding(b, TextBox.TextProperty)?.Path.Path ==
                (path == 0 ? real ? nameof(vm.RealMaximumDampingPercent) : nameof(vm.ComplexMaximumDampingPercent) : nameof(common.MaximumDampingPercent)));
            var apply = RefinementVisuals(batch).OfType<Button>().Single(b => Equals(b.Content, "应用到各阶"));
            var run = path == 0 ? real ? vm.FitRealModalCommand : vm.FitComplexModalCommand : path == 2 ? vm.FitMatrixDynamicsCommand : real ? vm.RefineSharedRealCommand : vm.RefineSharedEqualCommand;
            var rows = Rows(); var bounds = rows.Select(r => r.Read()).ToArray();
            Edit("100"); Assert.NotEmpty(Error()); Assert.False(run.CanExecute(null));
            apply.Command.Execute(null); await Idle();
            Assert.Same(rows, Rows()); Assert.NotEmpty(Error());
            Assert.False(vm.HasError, "A local batch-input failure must not leave an unrelated global error banner.");
            Edit("19.9"); await Idle();
            Assert.Empty(Error()); Assert.False(vm.HasError); Assert.True(run.CanExecute(null));
            Assert.Equal(bounds, Rows().Select(r => r.Read()));

            // Local corrections must neither overwrite nor dismiss an independent file error.
            Assert.False(await vm.OpenProjectAsync(files.Path("missing.mtproj"))); var fileError = vm.ErrorMessage;
            Edit("100"); apply.Command.Execute(null); await Idle(); Assert.Equal(fileError, vm.ErrorMessage);
            Edit("19.9"); apply.Command.Execute(null); await Idle(); Assert.Equal(fileError, vm.ErrorMessage);
            Assert.Empty(Error()); Assert.Equal(bounds, Rows().Select(r => r.Read()));
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.ExportResultsAsync(files.Path("after.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(path == 0 ? vm.PrepareCurrentDynamicsExport() : vm.PrepareCommonExport());
            Assert.True(await vm.ExportResultsAsync(files.Path("reopened.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("reopened.csv")));
            IReadOnlyList<RealModalBoundRow> Rows() => path == 0 ? real ? vm.RealModalBoundRows : vm.ComplexBoundRows : common.Rows;
            string Error() => path == 0 ? real ? vm.RealModalSearchError : vm.ComplexSearchError : common.Error;
            void Edit(string text) { high.SetCurrentValue(TextBox.TextProperty, text); high.GetBindingExpression(TextBox.TextProperty)!.UpdateSource(); }
        }
        finally { window.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });

    [Theory][InlineData(false)][InlineData(true)]
    public async Task FailedSingleBatchGenerationCannotSilentlyRunTheOldBounds(bool real)
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), RealModalFixture.Project(RealModalFixture.Create()));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            var initial = real ? vm.RealModalBoundRows : vm.ComplexBoundRows;
            initial[0].MinimumHz = initial[0].MaximumHz = "80";
            initial[1].MinimumHz = initial[1].MaximumHz = "100";
            if (real) await vm.FitRealModalAsync(); else await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            Assert.False(vm.HasError, vm.ErrorMessage);
            var rows = real ? vm.RealModalBoundRows : vm.ComplexBoundRows;
            if (real) { vm.SelectedRealModalSeedSource = vm.RealModalSeedSources.Single(s => s.Kind == RealModalSeedSource.PreviousRealModal); vm.ApplyRealModalDefaults(); }
            else { vm.SelectedComplexSeedSource = vm.ComplexSeedSources.Single(s => s.Kind == ComplexModalSeedSource.PreviousComplex); vm.ApplyComplexDefaults(); }
            Assert.Same(rows, real ? vm.RealModalBoundRows : vm.ComplexBoundRows);
            Assert.Contains("频率", real ? vm.RealModalSearchError : vm.ComplexSearchError);
            Assert.False((real ? vm.FitRealModalCommand : vm.FitComplexModalCommand).CanExecute(null));
            Assert.False(vm.HasError);
            // Viewing changes are not edits to search settings and must not dismiss the failed application.
            vm.AnalysisCurve = vm.Curves[1];
            Assert.NotEmpty(real ? vm.RealModalSearchError : vm.ComplexSearchError);
            if (real) vm.SelectedRealModalSeedSource = vm.SelectedRealModalSeedSource;
            else vm.SelectedComplexSeedSource = vm.SelectedComplexSeedSource;
            Assert.NotEmpty(real ? vm.RealModalSearchError : vm.ComplexSearchError);
            Assert.True(vm.SelectSingleModalResult(SingleModalResultKind.Original));
            Assert.NotEmpty(real ? vm.RealModalSearchError : vm.ComplexSearchError);
            // Completing the other fit must retain this unfinished draft and its failure.
            if (real) await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel); else await vm.FitRealModalAsync();
            Assert.False(vm.HasError, vm.ErrorMessage);
            Assert.NotEmpty(real ? vm.RealModalSearchError : vm.ComplexSearchError);
            Assert.True(real ? vm.RestoreRealSettings() : vm.RestoreComplexSettings());
            Assert.Empty(real ? vm.RealModalSearchError : vm.ComplexSearchError);
            if (real) { vm.SelectedRealModalSeedSource = vm.RealModalSeedSources.Single(s => s.Kind == RealModalSeedSource.PreviousRealModal); vm.ApplyRealModalDefaults(); }
            else { vm.SelectedComplexSeedSource = vm.ComplexSeedSources.Single(s => s.Kind == ComplexModalSeedSource.PreviousComplex); vm.ApplyComplexDefaults(); }
            Assert.NotEmpty(real ? vm.RealModalSearchError : vm.ComplexSearchError);
            if (real) vm.RealFrequencyPercent = "50"; else vm.ComplexFrequencyPercent = "50";
            Assert.Empty(real ? vm.RealModalSearchError : vm.ComplexSearchError);
            Assert.True((real ? vm.FitRealModalCommand : vm.FitComplexModalCommand).CanExecute(null));
        }
        finally { vm.DisposeSignals(); }
    }

    [Fact]
    public void FailedCommonBatchGenerationBlocksReadingOldBoundsUntilCorrected()
    {
        var editor = new CommonSearchEditor(() => { });
        editor.Bind("input", 15, 60, previous => [new("pole", previous ? 80 : 30, .02)], true, null, [new("pole", 80, 80, .001, .1)]);
        var rows = editor.Rows; editor.ContinuePrevious = true; editor.ApplyDefaults();
        Assert.Same(rows, editor.Rows); Assert.NotEmpty(editor.Error);
        Assert.Throws<ArgumentException>(() => editor.Read());
        Assert.Throws<ArgumentException>(() => editor.ReadMatrix());
        editor.FrequencyPercent = "50"; Assert.Empty(editor.Error); editor.Read();
        editor.FrequencyPercent = "20"; editor.ApplyDefaults(); Assert.NotEmpty(editor.Error);
        editor.Bind("input", 15, 60, _ => [new("pole", 30, .02)], false, null, null);
        Assert.False(editor.ContinuePrevious); Assert.Empty(editor.Error); Assert.Same(rows, editor.Rows); editor.Read();
    }

    [Fact]
    public async Task RemovingAnUnavailableSeedClearsItsBatchFailureButPreservesManualBounds()
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), RealModalFixture.Project(RealModalFixture.Create()));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            vm.ComplexBoundRows[0].MinimumHz = vm.ComplexBoundRows[0].MaximumHz = "80";
            vm.ComplexBoundRows[1].MinimumHz = vm.ComplexBoundRows[1].MaximumHz = "100";
            await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel); Assert.False(vm.HasError, vm.ErrorMessage);
            var rows = vm.RealModalBoundRows;
            vm.SelectedRealModalSeedSource = vm.RealModalSeedSources.Single(s => s.Kind == RealModalSeedSource.ComplexRefinement);
            vm.ApplyRealModalDefaults(); Assert.NotEmpty(vm.RealModalSearchError);
            vm.ClearSingleRefinementCommand.Execute(null);
            Assert.Equal(RealModalSeedSource.Original, vm.SelectedRealModalSeedSource.Kind);
            Assert.Same(rows, vm.RealModalBoundRows); Assert.Empty(vm.RealModalSearchError);
            Assert.True(vm.FitRealModalCommand.CanExecute(null));
        }
        finally { vm.DisposeSignals(); }
    }
}
