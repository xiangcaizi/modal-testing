using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;

internal static partial class Program
{
    private static async Task BuildManualMatrix(MainWindowViewModel vm, MainWindow window, string[] signals, string cases, string answers,
        Func<string, FrameworkElement?, Task> shot, List<object> reports)
    {
        vm.NewProject();
        for (var axis = 0; axis < 2; axis++)
        {
            await vm.OpenSignalAsync(signals[axis]); Require(vm.HasSignalRecording, vm.ErrorMessage); vm.SelectedTab = 10;
            vm.SignalStartSeconds = "0"; vm.SignalEndSeconds = "22"; vm.SignalSegmentLength = "8192";
            Require(vm.OpenFrequencyForCurrentRecord(), vm.ErrorMessage);
            var editor = vm.FrequencyTransferEditor!; editor.ReferenceIndex = 0; editor.AnalysisMode = 1;
            foreach (var response in editor.Responses) response.Included = response.Index != 0;
            editor.ImpactThreshold = "5"; editor.ImpactPreTrigger = "128";
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            var frequency = Descendants((FrameworkElement)window.Content).OfType<FrequencyWorkspaceView>().Single();
            var transferView = (SignalTransferView)frequency.FindName("TransferWorkspace");
            ((TabControl)transferView.FindName("TransferTabs")).SelectedIndex = 0;
            await shot(axis == 0 ? "31-matrix-x-record" : "32-matrix-y-record", null);
            await vm.DetectSignalImpactsAsync(editor); Require(editor.ImpactRows.Count == 3, editor.Message);
            editor.AcceptCleanImpacts(); Require(editor.ImpactReview?.AcceptedCount == 3, editor.Message);
            await vm.ComputeSignalTransferAsync(editor); Require(editor.Results.Count == 2, editor.Message);
            editor.MinimumHz = "20"; editor.MaximumHz = "220"; editor.ResultIndex = 0;
            vm.EnterModalFromFrequency(); Require(vm.CurrentSignalTransfer is not null, vm.ErrorMessage);
        }
        Require(vm.CaptureProject().Measurements.Count(m => m.Data.SignalTransfer is not null) == 4, "Matrix H1 entries missing.");
        Require(await vm.SaveProjectAsync(Path.Combine(cases, "04-双参考频响已准备.mtproj")), vm.ErrorMessage);
        vm.SelectedTab = 7; vm.CommonMethod = vm.CommonMethods[2]; vm.SharedMinimum = "20"; vm.SharedMaximum = "220";
        foreach (var selection in vm.SharedSelections) selection.IsSelected = true;
        vm.MatrixConditionsConfirmed = true; vm.PolyLowDegree = "2"; vm.PolyHighDegree = "10"; vm.CommonWorkflowStep = 0;
        await shot("33-matrix-input", null);
        await vm.CalculateCmifAsync(); Require(vm.HasCmif,vm.ErrorMessage);
        var matrixPanel=Descendants((FrameworkElement)window.Content).OfType<FrfMatrixPanel>().Single();
        ((Expander)matrixPanel.FindName("CmifSection")).IsExpanded=true;
        var cmifPlot=(OxyPlot.Wpf.PlotView)matrixPanel.FindName("MatrixPlot");
        await shot("33a-matrix-cmif",cmifPlot);
        await ShowDiagnosticTracker(window,cmifPlot);
        await shot("33a-matrix-cmif",cmifPlot);
        ((OxyPlot.IPlotView)cmifPlot).HideTracker();
        vm.ExportCmifCommand.Execute(null);
        Require(await vm.ExportResultsAsync(Path.Combine(answers,"04-CMIF奇异值.csv"),overwrite:true),vm.ErrorMessage);
        vm.SelectedTab=7; vm.CommonWorkflowStep=0;
        ((Expander)matrixPanel.FindName("CmifSection")).IsExpanded=false;
        await vm.ScanPolyreferenceAsync(); Require(vm.Polyreference is not null, vm.ErrorMessage);
        var panel = Descendants((FrameworkElement)window.Content).OfType<PolyreferencePanel>().Single();
        await shot("34-matrix-stability", Descendants(panel).OfType<OxyPlot.Wpf.PlotView>().First());
        foreach (var row in vm.PolyCandidates) row.Included = false;
        foreach (var hz in new[] { 60d, 150d })
        {
            var row = vm.PolyCandidates.MinBy(r => Math.Abs(r.Pole.FrequencyHz - hz))!;
            Require(Math.Abs(row.Pole.FrequencyHz - hz) < .25, "Matrix teaching mode missing."); vm.TogglePolyreferencePole(row.Pole.Key);
        }
        await vm.ReconstructPolyreferenceAsync(); Require(vm.Polyreference?.Reconstruction is not null, vm.ErrorMessage);
        var section = (Expander)panel.FindName("MatrixDynamicsSection"); section.IsExpanded = true;
        await shot("35-matrix-real-settings", section);
        await vm.FitMatrixDynamicsAsync(); Require(vm.MatrixDynamics is not null, vm.ErrorMessage); section.IsExpanded = false;
        vm.CommonWorkflowStep = 2;
        var common = Descendants((FrameworkElement)window.Content).OfType<CommonCurrentPanel>().Single();
        ((TabControl)common.FindName("ResultTabs")).SelectedIndex = 0;
        await shot("36-matrix-real-results", (FrameworkElement)common.FindName("Parameters"));
        for (var i = 0; i < 2; i++)
        {
            var expectedMass = i == 0 ? 2d : 4d;
            Require(Math.Abs(vm.CommonModes[i].MassKg!.Value / expectedMass - 1) < .01, "Matrix teaching mass differs.");
        }
        ((TabControl)common.FindName("ResultTabs")).SelectedIndex = 2; vm.CommonMode = vm.CommonModes[1];
        await shot("36b-matrix-shapes", (FrameworkElement)common.FindName("Components"));
        vm.ExportCommonShapesCommand.Execute(null);
        Require(vm.SelectedExportContentKind == ExportContent.CommonShapes, "Matrix shape export navigation failed.");
        Require(await vm.ExportResultsAsync(Path.Combine(answers, "04-振型分量.csv"), overwrite: true), vm.ErrorMessage);
        Require(vm.PrepareCommonExport(), vm.ErrorMessage); await shot("37-matrix-export", null);
        Require(await vm.ExportResultsAsync(Path.Combine(answers, "04-双参考完整模态参数.csv"), overwrite: true), vm.ErrorMessage);
        vm.SelectedExportContentKind = ExportContent.CommonCurves;
        Require(await vm.ExportResultsAsync(Path.Combine(answers, "04-双参考拟合频响.csv"), overwrite: true), vm.ErrorMessage);
        Require(await vm.SaveProjectAsync(Path.Combine(answers, "04-双参考实模态完成.mtproj")), vm.ErrorMessage);
        reports.Add(new { Case = 4, ReferenceCount = 2, ResponseCount = 2, Records = 2, HitsPerRecord = 3, Resolution = .25,
            Modes = vm.CommonModes, Components = vm.CommonCurrent!.Components, TruthMass = new[] { 2, 4 } });
    }
}
