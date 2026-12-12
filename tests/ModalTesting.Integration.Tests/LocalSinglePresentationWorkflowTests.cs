using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class UnifiedAnalysisWorkflowTests
{
    [Theory][InlineData(false, false)][InlineData(true, false)][InlineData(false, true)][InlineData(true, true)]
    public async Task LocalSingleViewerRetainsSignedResultsLinkedZoomAndExportIdentity(bool joint, bool spectral)
    {
        var item = SharedModalFixture.Create(modes: joint ? 2 : 1, spectral: spectral)[2];
        var vm = await Open(new([item], item.Definition.Id));
        vm.AnalysisSource = vm.MultiSources[spectral ? 1 : 0]; vm.AnalysisMethod = vm.AnalysisMethods[joint ? 1 : 0];
        vm.AnalysisMinimum = "95"; vm.AnalysisMaximum = joint ? "205" : "145"; vm.AnalysisSeeds = "120,175";
        await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        var snapshot = vm.LocalAnalysisSnapshot!; Assert.All(vm.AnalysisRows, row => Assert.True(row.StaticCompliance < 0));
        using var viewer = new SingleComparisonModel(vm);
        Assert.Single(viewer.Cards); Assert.Single(viewer.Results); Assert.False(viewer.CanCompareOriginal);
        vm.MeasurementSetup.Name = "重命名后的局部响应"; Assert.True(vm.ApplyMeasurement(), vm.ErrorMessage);
        Assert.Equal(vm.MeasurementSetup.Name, viewer.Cards[0].Channel.Name);
        Assert.True(viewer.PrepareExport());
        Assert.Equal(joint ? ExportSource.JointFit : spectral ? ExportSource.ImpactFit : ExportSource.ImportedFit, vm.SelectedExportSource!.Kind);
        Assert.Equal(ExportContent.Parameters, vm.SelectedExportContent.Kind);
        var before = Path.Combine(directory, "before.csv"); Assert.True(await vm.ExportResultsAsync(before), vm.ErrorMessage);
        var csv = await File.ReadAllTextAsync(before);
        var cards = viewer.Cards; viewer.SelectedMode = viewer.Modes.Last();
        Assert.Same(cards, viewer.Cards); Assert.Equal(joint ? 2 : 1, vm.SelectedLocalAnalysisMode!.Number);
        foreach (var plot in new[] { vm.AnalysisResultPlot!, vm.AnalysisResidualPlot!, cards[0].Primary, cards[0].Phase! })
            Assert.Equal(vm.SelectedLocalAnalysisMode.FrequencyHz, Assert.Single(plot.Annotations.OfType<LineAnnotation>(), a => Equals(a.Tag, "result-mode")).X);
        viewer.Cards[0].Primary.Axes[0].Zoom(110, 140); vm.AnalysisResultPlot!.Axes[0].Zoom(105, 142);
        var rows = vm.AnalysisRows;
        foreach (var curve in vm.Curves)
        {
            vm.AnalysisCurve = curve; viewer.Presentation = curve.Label;
            Assert.Same(rows, vm.AnalysisRows);
            Assert.Equal(snapshot.Channels[0].Samples.Select(s => ModalResultPlots.Component(s.Value, curve.Label)),
                Assert.IsAssignableFrom<LineSeries>(viewer.Cards[0].Primary.Series[1]).Points.Select(p => p.Y));
            Assert.Equal(snapshot.Channels[0].Samples.Select(s => ModalResultPlots.Component(s.Value, curve.Label)),
                Assert.IsAssignableFrom<LineSeries>(vm.AnalysisResultPlot!.Series[1]).Points.Select(p => p.Y));
            CheckRange(viewer.Cards[0].Primary, 110, 140); CheckRange(vm.AnalysisResultPlot, 105, 142); CheckRange(vm.AnalysisResidualPlot!, 105, 142);
        }
        Assert.True(await vm.SaveProjectAsync(ProjectPath), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        Assert.Equal(snapshot.Fingerprint, vm.LocalAnalysisSnapshot!.Fingerprint);
        Assert.Equal(joint ? 2 : 1, vm.SelectedLocalAnalysisMode!.Number); CheckRange(viewer.Cards[0].Primary, 110, 140);
        Assert.True(viewer.PrepareExport()); var after = Path.Combine(directory, "after.csv");
        Assert.True(await vm.ExportResultsAsync(after), vm.ErrorMessage); Assert.Equal(csv, await File.ReadAllTextAsync(after)); Assert.False(vm.IsDirty);
        vm.AnalysisMethod = vm.AnalysisMethods[2]; Assert.Empty(viewer.Cards); Assert.Null(viewer.SelectedMode); Assert.Null(vm.LocalAnalysisSnapshot);
        vm.AnalysisMethod = vm.AnalysisMethods[joint ? 1 : 0]; Assert.Single(viewer.Cards); Assert.Equal(snapshot.Fingerprint, vm.LocalAnalysisSnapshot!.Fingerprint);
        vm.ClearAnalysisCommand.Execute(null); Assert.Empty(viewer.Cards); Assert.Empty(vm.AnalysisRows); Assert.Null(vm.SelectedLocalAnalysisMode);
        Assert.False(viewer.PrepareExport()); Assert.False(viewer.ResetCommand.CanExecute(null));
        vm.DisposeSignals();
        static void CheckRange(PlotModel plot, double low, double high)
        { ((IPlotModel)plot).Update(true); Assert.Equal(low, plot.Axes[0].ActualMinimum, 8); Assert.Equal(high, plot.Axes[0].ActualMaximum, 8); }
    }

    [Fact]
    public async Task OneViewerSwitchesBetweenAdvancedAndLocalResultsWithoutKeepingOldParameters()
    {
        var vm = await Open(ModalFocusFixture.Single()); using var viewer = new SingleComparisonModel(vm);
        Assert.True(vm.HasAdvancedReconstruction); var original = viewer.Cards;
        vm.AnalysisMethod = vm.AnalysisMethods[0]; vm.AnalysisMinimum = "55"; vm.AnalysisMaximum = "90";
        await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.NotSame(original, viewer.Cards); Assert.Single(viewer.Modes); Assert.Equal("LocalFit", viewer.SelectedResultKey);
        vm.AnalysisMethod = vm.AnalysisMethods[2]; Assert.True(vm.HasAdvancedReconstruction);
        Assert.Equal(vm.CurrentModalParameters.Count, viewer.Modes.Count); Assert.NotEqual("LocalFit", viewer.SelectedResultKey);
        vm.NewProject(); Assert.Empty(viewer.Cards); Assert.Empty(viewer.Modes); Assert.Empty(viewer.Results); Assert.Null(viewer.SelectedModeKey);
        vm.DisposeSignals();
    }
}

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public Task LocalSingleParameterCellsAndViewerKeepSelectionAndSignedCopyConsistent(bool joint) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware()); var panel = new ModalAnalysisView();
        var window = new Window { DataContext = vm, Content = panel, Width = 1050, Height = 800, Left = -10000, Top = -10000, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            var item = SharedModalFixture.Create(modes: joint ? 2 : 1)[2];
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), new([item], item.Definition.Id));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            vm.AnalysisMethod = vm.AnalysisMethods[joint ? 1 : 0]; vm.AnalysisMinimum = "95"; vm.AnalysisMaximum = joint ? "205" : "145"; vm.AnalysisSeeds = "120,175";
            await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage); window.Show(); await Idle();
            var table = (DataGrid)panel.FindName("ModesTable"); var row = vm.AnalysisRows.Last(); table.CurrentCell = new(row, table.Columns[1]);
            Assert.Equal(row, vm.SelectedLocalAnalysisMode); Assert.Equal(DataGridSelectionUnit.Cell, table.SelectionUnit);
            table.SelectedCells.Add(new(row, table.Columns[1])); table.SelectedCells.Add(new(row, table.Columns[3]));
            var text = ResultTableCopy.SelectedText(table); Assert.Contains(row.StaticCompliance.ToString("R", CultureInfo.InvariantCulture), text);
            Assert.Contains("带符号柔度", text); Assert.True(row.StaticCompliance < 0);
            using var viewer = new SingleComparisonModel(vm); viewer.SelectedMode = viewer.Modes.First(); await Idle();
            Assert.Equal(vm.SelectedLocalAnalysisMode, table.CurrentCell.Item); Assert.Equal(text, ResultTableCopy.SelectedText(table));
            var sort = ResultTableSort.Enable(table); sort.Sort(table.Columns[1], false); sort.Sort(table.Columns[1], false);
            Assert.Equal(text, ResultTableCopy.SelectedText(table));
            foreach (var curve in vm.Curves) { vm.AnalysisCurve = curve; await Idle(); Assert.Equal(text, ResultTableCopy.SelectedText(table)); }
            Assert.True(((Button)panel.FindName("OpenSingleComparison")).IsVisible);
            vm.ClearAnalysisCommand.Execute(null); await Idle(); Assert.Empty(table.Items); Assert.Empty(table.SelectedCells); Assert.Empty(viewer.Cards);
        }
        finally { window.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });
}
