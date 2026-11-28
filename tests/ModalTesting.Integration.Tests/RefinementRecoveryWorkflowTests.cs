using System.Globalization;
using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;

namespace ModalTesting.Integration.Tests;

public sealed partial class CommonSearchWorkflowTests
{
    [Theory][InlineData(false, false)][InlineData(false, true)][InlineData(true, false)][InlineData(true, true)]
    public async Task CommonRefinementRecoveryPreservesCurrentModelAndUnrelatedDrafts(bool matrix, bool refined)
    {
        var vm = await Open(matrix); await Fit(vm, matrix); Assert.False(vm.HasError, vm.ErrorMessage);
        vm.SelectCommonResult(refined ? matrix ? CommonModalResultKind.RealModal : CommonModalResultKind.ComplexRefinement : CommonModalResultKind.Original);
        await vm.SaveProjectAsync(PathFor("baseline.mtproj"));
        var editor = matrix ? vm.MatrixSearch : vm.SharedSearch; Assert.False(editor.SettingsPending);
        var applied = editor.Read(); var model = vm.CommonCurrent; var plot = vm.CommonFitPlot;
        Assert.True(vm.PrepareCommonExport()); vm.SelectedExportContentKind = ExportContent.CommonCurves;
        Assert.True(await vm.ExportResultsAsync(PathFor("before.csv")), vm.ErrorMessage);
        var notifications = 0; editor.PropertyChanged += (_, _) => notifications++;
        foreach (var (target, field) in new (object, string)[] {
            (editor, nameof(editor.FrequencyPercent)), (editor, nameof(editor.MinimumDampingPercent)), (editor, nameof(editor.MaximumDampingPercent)),
            (editor.Rows[0], nameof(RealModalBoundRow.MinimumHz)), (editor.Rows[0], nameof(RealModalBoundRow.MaximumHz)),
            (editor.Rows[0], nameof(RealModalBoundRow.MinimumDampingPercent)), (editor.Rows[0], nameof(RealModalBoundRow.MaximumDampingPercent)) })
        {
            // Restore replaces rows; address the current row after each reset.
            var current = target is RealModalBoundRow ? editor.Rows[0] : target;
            var property = current.GetType().GetProperty(field)!;
            var old = double.Parse((string)property.GetValue(current)!, CultureInfo.InvariantCulture);
            property.SetValue(current, (old * 1.001).ToString("R", CultureInfo.InvariantCulture));
            Assert.True(editor.SettingsPending, field); Assert.True(editor.RestoreAppliedCommand.CanExecute(null));
            Assert.True(editor.RestoreApplied()); Assert.False(editor.SettingsPending, field);
        }
        Assert.True(notifications > 0);
        editor.ContinuePrevious = !editor.ContinuePrevious;
        Assert.True(editor.SettingsPending); Assert.True(editor.RestoreApplied());
        vm.SharedMinimum = "scan-draft";
        if (matrix) vm.PolyCandidates[0].Included = !vm.PolyCandidates[0].Included;
        else vm.SharedAdvancedRows[0].Included = !vm.SharedAdvancedRows[0].Included;
        vm.SharedNoiseAssumptionsConfirmed = !vm.SharedNoiseAssumptionsConfirmed; var noise = vm.SharedNoiseAssumptionsConfirmed;
        editor.Rows[0].MinimumHz = "unfinished";
        Assert.Contains("已计算结果", editor.PendingNotice); Assert.True(editor.RestoreApplied());
        Assert.Empty(editor.Error); Assert.False(editor.RestoreApplied()); Assert.False(editor.RestoreAppliedCommand.CanExecute(null));
        Assert.Equal(applied.SeedSource, editor.Read().SeedSource); Assert.Equal(applied.Bounds, editor.Read().Bounds);
        Assert.Same(model, vm.CommonCurrent); Assert.Same(plot, vm.CommonFitPlot);
        Assert.True(vm.CommonScanPending); Assert.True(vm.CommonSelectionPending); Assert.Equal(noise, vm.SharedNoiseAssumptionsConfirmed); Assert.False(vm.IsDirty);
        Assert.Equal(ExportContent.CommonCurves, vm.SelectedExportContentKind);
        Assert.True(await vm.ExportResultsAsync(PathFor("after.csv")), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(PathFor("before.csv")), await File.ReadAllTextAsync(PathFor("after.csv")));
        Assert.True(await vm.SaveProjectAsync(PathFor("saved.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathFor("saved.mtproj")), vm.ErrorMessage);
        Assert.Equal(model!.Kind, vm.CommonCurrent!.Kind); Assert.False((matrix ? vm.MatrixSearch : vm.SharedSearch).SettingsPending);
        vm.DisposeSignals();
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task CommonPendingSettingsFollowSuccessfulFitCancellationReopenAndRemoval(bool matrix)
    {
        var vm = await Open(matrix); var editor = matrix ? vm.MatrixSearch : vm.SharedSearch;
        Assert.False(editor.RestoreAppliedCommand.CanExecute(null)); await Fit(vm, matrix); Assert.False(vm.HasError, vm.ErrorMessage);
        var baseline = vm.CommonCurrent;
        var row = editor.Rows[0]; row.MinimumHz = row.MaximumHz = matrix ? "27.25" : "70";
        editor.ContinuePrevious = true; Assert.True(editor.SettingsPending);
        if (matrix) await vm.FitMatrixDynamicsAsync(new(true)); else await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel, new(true));
        Assert.Same(baseline, vm.CommonCurrent); Assert.True(editor.SettingsPending);
        await Fit(vm, matrix); Assert.False(vm.HasError, vm.ErrorMessage); Assert.False(editor.SettingsPending);
        var updated = editor.Read(); row = editor.Rows[0]; row.MinimumHz = "bad";
        Assert.True(editor.RestoreApplied()); Assert.Equal(updated.Bounds, editor.Read().Bounds); Assert.True(editor.ContinuePrevious);
        Assert.True(await vm.SaveProjectAsync(PathFor("updated.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathFor("updated.mtproj")), vm.ErrorMessage);
        editor = matrix ? vm.MatrixSearch : vm.SharedSearch; Assert.False(editor.SettingsPending); Assert.True(editor.ContinuePrevious);
        editor.Rows[0].MinimumHz = "draft"; vm.ClearCommonRefinementCommand.Execute(null);
        Assert.False(editor.SettingsPending); Assert.False(editor.RestoreAppliedCommand.CanExecute(null)); Assert.Equal("draft", editor.Rows[0].MinimumHz);
        vm.DisposeSignals();
    }

    [Fact]
    public void CommonRecoverySupportsLegacyBoundsAndRespectsEditLock()
    {
        var editable = true;
        var editor = new CommonSearchEditor(() => { }, () => editable);
        RealModalBounds[] bounds = [new("pole", 20, 40, .001, .1)];
        editor.Bind("scan", 10, 100, _ => [new("pole", 30, .02)], true, null, bounds);
        Assert.False(editor.SettingsPending); editor.Rows[0].MinimumHz = "bad"; editable = false;
        Assert.False(editor.RestoreAppliedCommand.CanExecute(null)); Assert.False(editor.RestoreApplied());
        Assert.False(editor.ApplyDefaultsCommand.CanExecute(null)); editor.ApplyDefaults(); Assert.Equal("bad", editor.Rows[0].MinimumHz);
        editable = true; Assert.True(editor.RestoreApplied()); Assert.Equal(bounds, editor.Read().Bounds); Assert.False(editor.SettingsPending);
        editor.Bind(null, 0, 0, _ => [], false, null, null); Assert.False(editor.RestoreApplied());
    }
}

public sealed partial class RealModalWorkflowTests
{
    [Theory]
    [InlineData(false, SingleModalResultKind.Original)][InlineData(false, SingleModalResultKind.ComplexRefinement)][InlineData(false, SingleModalResultKind.RealModal)]
    [InlineData(true, SingleModalResultKind.Original)][InlineData(true, SingleModalResultKind.ComplexRefinement)][InlineData(true, SingleModalResultKind.RealModal)]
    public async Task SingleRefinementRecoveryPreservesOtherDraftsAndCurrentExport(bool real, SingleModalResultKind kind)
    {
        var vm = await Prepare(); await vm.FitRealModalAsync(); await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        Assert.False(vm.HasError, vm.ErrorMessage); vm.SelectSingleModalResult(kind); await vm.SaveProjectAsync(PathOf("baseline.mtproj"));
        var before = vm.AdvancedModal!; var plot = vm.AnalysisResultPlot; var candidates = vm.AdvancedRows;
        Assert.False(vm.RealModalSettingsPending); Assert.False(vm.ComplexSettingsPending);
        Assert.True(vm.PrepareCurrentDynamicsExport()); vm.SelectedExportContentKind = ExportContent.DynamicsComparison;
        Assert.True(await vm.ExportResultsAsync(PathOf("before.csv")), vm.ErrorMessage);
        vm.AdvancedHighOrder = "scan-draft"; vm.AdvancedRows[0].Included = !vm.AdvancedRows[0].Included;
        vm.RealModalBoundRows[0].MinimumHz = "real-draft"; vm.ComplexBoundRows[0].MaximumHz = "complex-draft";
        var other = real ? vm.ComplexBoundRows : vm.RealModalBoundRows;
        vm.SingleNoiseConfirmed = !vm.SingleNoiseConfirmed; var noise = vm.SingleNoiseConfirmed;
        if (real) { vm.RealModalNonnegative = !vm.RealModalNonnegative; vm.RealModalReverseForce = !vm.RealModalReverseForce; vm.RealFrequencyPercent = "bad"; vm.SelectedRealModalSeedSource = vm.RealModalSeedSources.Single(s => s.Kind == RealModalSeedSource.PreviousRealModal); }
        else { vm.ComplexFrequencyPercent = "bad"; vm.SelectedComplexSeedSource = vm.ComplexSeedSources.Single(s => s.Kind == ComplexModalSeedSource.PreviousComplex); vm.SelectedComplexWeighting = vm.ComplexWeightings.Single(w => w.Kind == SharedRefinementWeighting.H1OutputNoise); }
        var command = real ? vm.RestoreRealSettingsCommand : vm.RestoreComplexSettingsCommand;
        Assert.True(command.CanExecute(null)); Assert.True(real ? vm.RestoreRealSettings() : vm.RestoreComplexSettings());
        Assert.False(real ? vm.RealModalSettingsPending : vm.ComplexSettingsPending); Assert.False(command.CanExecute(null));
        Assert.Same(other, real ? vm.ComplexBoundRows : vm.RealModalBoundRows); Assert.True(real ? vm.ComplexSettingsPending : vm.RealModalSettingsPending);
        Assert.Same(before, vm.AdvancedModal); Assert.Same(plot, vm.AnalysisResultPlot); Assert.Same(candidates, vm.AdvancedRows);
        Assert.True(vm.SingleScanPending); Assert.True(vm.SingleSelectionPending); Assert.Equal(noise, vm.SingleNoiseConfirmed); Assert.False(vm.IsDirty);
        Assert.Equal(ExportContent.DynamicsComparison, vm.SelectedExportContentKind);
        Assert.True(await vm.ExportResultsAsync(PathOf("after.csv")), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(PathOf("before.csv")), await File.ReadAllTextAsync(PathOf("after.csv")));
        Assert.True(await vm.SaveProjectAsync(PathOf("recovered.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathOf("recovered.mtproj")), vm.ErrorMessage);
        Assert.Equal(kind, vm.AdvancedModal!.CurrentResult); Assert.False(vm.RealModalSettingsPending); Assert.False(vm.ComplexSettingsPending);
        vm.DisposeSignals();
    }

    [Fact]
    public async Task RealRecoveryDoesNotPretendARemovedComplexSeedStillExists()
    {
        var vm = await Prepare(); await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        vm.SelectedRealModalSeedSource = vm.RealModalSeedSources.Single(s => s.Kind == RealModalSeedSource.ComplexRefinement);
        await vm.FitRealModalAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        vm.ClearSingleRefinementCommand.Execute(null); vm.RealModalBoundRows[0].MinimumHz = "unfinished";
        var result = vm.AdvancedModal; var rows = vm.RealModalBoundRows;
        Assert.Contains("已移除", vm.RealSettingsRestoreUnavailable); Assert.False(vm.RestoreRealSettingsCommand.CanExecute(null));
        Assert.False(vm.RestoreRealSettings()); Assert.Same(result, vm.AdvancedModal); Assert.Same(rows, vm.RealModalBoundRows);
        vm.DisposeSignals();
    }
}
