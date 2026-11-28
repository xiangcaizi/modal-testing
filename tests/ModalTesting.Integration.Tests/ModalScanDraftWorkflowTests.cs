using System.IO;
using System.Globalization;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;

namespace ModalTesting.Integration.Tests;

public sealed partial class CommonSearchWorkflowTests
{
    [Theory]
    [InlineData(false, "SharedMinimum")][InlineData(true, "SharedMinimum")]
    [InlineData(false, "SharedMaximum")][InlineData(true, "SharedMaximum")]
    [InlineData(false, "SharedLowOrder")][InlineData(true, "PolyLowDegree")]
    [InlineData(false, "SharedHighOrder")][InlineData(true, "PolyHighDegree")]
    [InlineData(false, "SharedFrequencyTolerance")][InlineData(true, "PolyFrequencyTolerance")]
    [InlineData(false, "SharedDampingTolerance")][InlineData(true, "PolyDampingTolerance")]
    [InlineData(false, "SharedStableTransitions")][InlineData(true, "PolyTransitions")]
    [InlineData(true, "PolyMac")]
    [InlineData(false, "inputs")][InlineData(true, "inputs")]
    [InlineData(false, "source")][InlineData(true, "source")]
    public async Task CommonScanDraftPreventsComputingWithOldInputAndKeepsResult(bool matrix, string field)
    {
        var vm = await Open(matrix);
        var reconstruct = matrix ? vm.ReconstructPolyCommand : vm.ReconstructSharedAdvancedCommand;
        var refine = matrix ? vm.FitMatrixDynamicsCommand : vm.RefineSharedEqualCommand;
        Assert.True(reconstruct.CanExecute(null)); Assert.True(refine.CanExecute(null));
        var result = vm.CommonCurrent;
        var scan = matrix ? (object)vm.Polyreference! : vm.AdvancedSharedModal!;
        var property = typeof(MainWindowViewModel).GetProperty(field);
        var original = property?.GetValue(vm);
        var source = vm.SharedSource;
        var inputs = vm.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).ToHashSet();
        if (field == "inputs") vm.SharedSelections.First(s => s.IsSelected).IsSelected = false;
        else if (field == "source") vm.SharedSource = vm.MultiSources.First(s => s.Kind != source.Kind);
        else property!.SetValue(vm, "unfinished");

        Assert.False(reconstruct.CanExecute(null)); Assert.False(refine.CanExecute(null));
        Assert.True(vm.CommonScanPending); Assert.True(vm.CommonCalculationPending);
        Assert.Contains("重新扫描", vm.CommonSelectionNotice);
        if (matrix) await vm.ReconstructPolyreferenceAsync(); else await vm.ReconstructSharedAdvancedAsync();
        await Fit(vm, matrix);
        Assert.Same(scan, matrix ? (object)vm.Polyreference! : vm.AdvancedSharedModal!);
        Assert.Same(result, vm.CommonCurrent); Assert.False(vm.IsDirty); Assert.False(vm.HasError, vm.ErrorMessage);

        if (field == "inputs") foreach (var row in vm.SharedSelections) row.IsSelected = inputs.Contains(row.Id);
        else if (field == "source") vm.SharedSource = source;
        else property!.SetValue(vm, original);
        Assert.True(reconstruct.CanExecute(null)); Assert.True(refine.CanExecute(null));
        Assert.False(vm.CommonScanPending);
        vm.DisposeSignals();
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task CommonAppliedTolerancePrecisionAndPendingNotificationsRemainAccurate(bool matrix)
    {
        var vm = await Open(matrix);
        if (matrix) { vm.PolyFrequencyTolerance = "1.2345678912"; vm.PolyDampingTolerance = "12.345678912"; await vm.ScanPolyreferenceAsync(); }
        else { vm.SharedFrequencyTolerance = "1.2345678912"; vm.SharedDampingTolerance = "12.345678912"; await vm.ScanSharedAdvancedAsync(); }
        Assert.False(vm.HasError, vm.ErrorMessage); Assert.False(vm.CommonScanPending);
        Assert.True(await vm.SaveProjectAsync(PathFor("precision.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathFor("precision.mtproj")), vm.ErrorMessage); Assert.False(vm.CommonScanPending);
        var events = new List<string?>(); vm.PropertyChanged += (_, e) => events.Add(e.PropertyName);
        var old = vm.SharedMinimum; vm.SharedMinimum = "41";
        Assert.Contains(nameof(vm.CommonScanNotice), events); Assert.Contains("分析频段", vm.CommonScanNotice);
        vm.SharedMinimum = double.Parse(old, CultureInfo.InvariantCulture).ToString("F12", CultureInfo.InvariantCulture);
        Assert.False(vm.CommonScanPending);
        vm.SharedMinimum = old;
        if (matrix) vm.PolyHighDegree += ".0"; else vm.SharedHighOrder += ".0";
        Assert.True(vm.CommonScanPending); Assert.Contains("扫描阶次", vm.CommonScanNotice);
        vm.DisposeSignals();
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task CommonPendingScanStillExportsSavesAndRemovesComputedRefinement(bool matrix)
    {
        var vm = await Open(matrix); await Fit(vm, matrix); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.True(vm.PrepareCommonExport()); vm.SelectedExportContentKind = ExportContent.CommonCurves;
        Assert.True(await vm.ExportResultsAsync(PathFor("before.csv")), vm.ErrorMessage);
        var modes = vm.CommonModes.ToArray();
        vm.SharedMaximum = "unfinished";
        Assert.False((matrix ? vm.FitMatrixDynamicsCommand : vm.RefineSharedEqualCommand).CanExecute(null));
        Assert.True(await vm.ExportResultsAsync(PathFor("pending.csv")), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(PathFor("before.csv")), await File.ReadAllTextAsync(PathFor("pending.csv")));
        Assert.True(await vm.SaveProjectAsync(PathFor("pending.mtproj")), vm.ErrorMessage);
        Assert.Equal("unfinished", vm.SharedMaximum);
        Assert.True(vm.ClearCommonRefinementCommand.CanExecute(null)); vm.ClearCommonRefinementCommand.Execute(null);
        Assert.Equal("unfinished", vm.SharedMaximum); Assert.Equal(CommonModalResultKind.Original, vm.CommonCurrent!.Kind);
        Assert.True(await vm.OpenProjectAsync(PathFor("pending.mtproj")), vm.ErrorMessage);
        Assert.Equal(modes, vm.CommonModes); Assert.True((matrix ? vm.FitMatrixDynamicsCommand : vm.RefineSharedEqualCommand).CanExecute(null));
        vm.DisposeSignals();
    }
}

public sealed partial class RealModalWorkflowTests
{
    [Theory][InlineData("AnalysisMinimum")][InlineData("AnalysisMaximum")][InlineData("AdvancedHighOrder")][InlineData("AdvancedFrequencyTolerance")]
    public async Task SingleScanDraftUsesSameComputeGuardAsCommon(string field)
    {
        var vm = await Prepare(); var before = vm.AdvancedModal;
        var property = typeof(MainWindowViewModel).GetProperty(field)!; var value = property.GetValue(vm);
        var notifications = 0; vm.ReconstructAdvancedCommand.CanExecuteChanged += (_, _) => notifications++;
        property.SetValue(vm, "unfinished");
        Assert.True(notifications > 0); notifications = 0;
        Assert.False(vm.ReconstructAdvancedCommand.CanExecute(null)); Assert.False(vm.RefineSingleEqualCommand.CanExecute(null)); Assert.False(vm.FitRealModalCommand.CanExecute(null));
        await vm.ReconstructAdvancedAsync(); await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel); await vm.FitRealModalAsync();
        Assert.Same(before, vm.AdvancedModal); Assert.False(vm.IsDirty);
        property.SetValue(vm, value);
        Assert.True(notifications > 0);
        Assert.True(vm.ReconstructAdvancedCommand.CanExecute(null)); Assert.True(vm.RefineSingleEqualCommand.CanExecute(null)); Assert.True(vm.FitRealModalCommand.CanExecute(null));
        vm.DisposeSignals();
    }

    [Fact]
    public async Task SingleAppliedTolerancePrecisionSurvivesScanAndReopenWithoutFalsePending()
    {
        var vm = await Prepare(); vm.AdvancedFrequencyTolerance = "1.2345678912"; vm.AdvancedDampingTolerance = "12.345678912";
        await vm.ScanAdvancedAsync(); Assert.False(vm.HasError, vm.ErrorMessage); Assert.False(vm.SingleScanPending);
        Assert.True(await vm.SaveProjectAsync(PathOf("precision.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathOf("precision.mtproj")), vm.ErrorMessage); Assert.False(vm.SingleScanPending);
        vm.AdvancedHighOrder += ".0"; Assert.True(vm.SingleScanPending); Assert.False(vm.ReconstructAdvancedCommand.CanExecute(null));
        vm.DisposeSignals();
    }
}
