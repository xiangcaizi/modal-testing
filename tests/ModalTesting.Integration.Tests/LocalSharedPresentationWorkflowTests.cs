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

public sealed partial class SharedModalWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task LocalSharedViewerUsesExistingSignedResultsAndRoundTripsWithoutChangingExports(bool spectral)
    {
        var vm = await Open(spectral, result: true); var result = vm.SharedModal!;
        using var gallery = new CommonComparisonModel(vm);
        Assert.Equal(result.Channels.Count, gallery.Cards.Count); Assert.Single(gallery.Results);
        Assert.False(gallery.CanCompareOriginal);
        foreach (var card in gallery.Cards)
        {
            var index = result.Input.Channels.ToList().FindIndex(c => c.Definition.Id == card.Channel.Definition.Id);
            Assert.Equal(result.Channels[index].Samples.Select(p => p.Magnitude), Assert.IsAssignableFrom<LineSeries>(card.Primary.Series[1]).Points.Select(p => p.Y));
            Assert.Equal(result.Channels[index].Samples.Select(p => p.Value.Phase * 180 / Math.PI), Assert.IsAssignableFrom<LineSeries>(card.Phase!.Series[1]).Points.Select(p => p.Y));
        }
        Assert.True(gallery.PrepareExport()); Assert.Equal(ExportSource.SharedModes, vm.SelectedExportSource!.Kind);
        Assert.Equal(ExportContent.Parameters, vm.SelectedExportContent.Kind);
        Assert.True(await vm.ExportResultsAsync(PathFor("before.csv")), vm.ErrorMessage);
        var export = await File.ReadAllTextAsync(PathFor("before.csv"));
        gallery.Cards[0].Primary.Axes[0].Zoom(110, 190);
        var cards = gallery.Cards;
        gallery.SelectedModeKey = "2";
        Assert.Equal(2, vm.SelectedSharedMode!.Number); Assert.Same(cards, gallery.Cards);
        foreach (var plot in gallery.Cards.SelectMany(c => new[] { c.Primary, c.Phase! }).Append(vm.SharedFitPlot!))
            Assert.Equal(vm.SelectedSharedMode.FrequencyHz, Assert.Single(plot.Annotations.OfType<LineAnnotation>()).X);
        foreach (var curve in new[] { "幅值", "相位", "实部", "虚部" })
        {
            gallery.Presentation = curve; vm.SharedLocalCurve = curve;
            foreach (var card in gallery.Cards)
            {
                Assert.Equal(card.Channel.Samples.Select(s => ModalResultPlots.Component(s.Value, curve)), Assert.IsAssignableFrom<LineSeries>(card.Primary.Series[1]).Points.Select(p => p.Y));
                ((IPlotModel)card.Primary).Update(true);
                Assert.Equal(110, card.Primary.Axes[0].ActualMinimum); Assert.Equal(190, card.Primary.Axes[0].ActualMaximum);
            }
        }
        vm.SharedFitPlot!.Axes[0].Zoom(115, 185); var local = vm.SharedFitPlot;
        vm.SelectedSharedMode = vm.SharedModes[0]; Assert.Same(local, vm.SharedFitPlot);
        var rows = vm.SharedShapeRows;
        vm.SelectedSharedPoint = vm.SharedPoints.Last(); vm.SharedLocalCurve = "相位";
        Assert.Same(rows, vm.SharedShapeRows);
        foreach (var plot in new[] { vm.SharedFitPlot!, vm.SharedResidualPlot! })
        { ((IPlotModel)plot).Update(true); Assert.Equal(115, plot.Axes[0].ActualMinimum); Assert.Equal(185, plot.Axes[0].ActualMaximum); }
        Assert.Equal(result.Channels.Last().Residuals.Select(p => p.Magnitude), Assert.IsAssignableFrom<LineSeries>(vm.SharedResidualPlot!.Series[0]).Points.Select(p => p.Y));
        Assert.True(await vm.SaveProjectAsync(PathFor("saved.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathFor("saved.mtproj")), vm.ErrorMessage);
        Assert.True(gallery.PrepareExport()); Assert.True(await vm.ExportResultsAsync(PathFor("after.csv")), vm.ErrorMessage);
        Assert.Equal(export, await File.ReadAllTextAsync(PathFor("after.csv")));
        vm.ExportSharedShapesCommand.Execute(null); Assert.Equal(ExportContent.Shapes, vm.SelectedExportContent.Kind);
        Assert.True(await vm.ExportResultsAsync(PathFor("shapes.csv")), vm.ErrorMessage);
        Assert.False(vm.IsDirty);
        vm.ClearSharedCommand.Execute(null);
        Assert.Empty(gallery.Cards); Assert.Empty(gallery.Modes); Assert.False(gallery.PrepareExport());
        Assert.False(vm.ResetSharedLocalZoomCommand.CanExecute(null));
        Assert.Null(vm.SharedFitPlot); Assert.Empty(vm.SharedShapeRows);
    }
}

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task LocalSharedTablesFollowViewedModeAndCopyWithoutChangingTheSavedResult() => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        var panel = new LocalSharedResultPanel();
        var window = new Window { DataContext = vm, Content = new ScrollViewer { Content = panel }, Width = 760, Height = 600,
            Left = -10000, Top = -10000, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            var items = SharedModalFixture.Create();
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), new(items, items[0].Definition.Id, sharedModal: SharedModalFixture.Exact(items)));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            window.Show(); await Idle();
            var grid = (DataGrid)panel.FindName("Parameters"); var tabs = (TabControl)panel.FindName("ResultTabs");
            var row = vm.SharedModes.Last(); grid.CurrentCell = new(row, grid.Columns[1]);
            Assert.Same(row, vm.SelectedSharedMode);
            grid.SelectedCells.Add(new(row, grid.Columns[1])); grid.SelectedCells.Add(new(row, grid.Columns[2]));
            var text = ResultTableCopy.SelectedText(grid);
            Assert.StartsWith("频率 Hz\t阻尼 %", text); Assert.Contains(row.FrequencyHz.ToString("R", CultureInfo.InvariantCulture), text);
            Assert.Equal(DataGridSelectionUnit.Cell, grid.SelectionUnit);
            using var gallery = new CommonComparisonModel(vm);
            gallery.SelectedModeKey = "1"; await Idle();
            Assert.Same(vm.SharedModes[0], grid.CurrentCell.Item); Assert.Equal(text, ResultTableCopy.SelectedText(grid));
            var sort = ResultTableSort.Enable(grid); sort.Sort(grid.Columns[1], false); sort.Sort(grid.Columns[1], false);
            Assert.Equal(text, ResultTableCopy.SelectedText(grid));
            tabs.SelectedIndex = 2; await Idle();
            var selector = (ComboBox)panel.FindName("ModeSelector"); selector.SelectedItem = row; await Idle();
            var components = (DataGrid)panel.FindName("Components");
            var shape = vm.SharedShapeRows[3]; components.SelectedCells.Add(new(shape, components.Columns[5]));
            Assert.Contains(shape.RelativeComponent.ToString("R", CultureInfo.InvariantCulture), ResultTableCopy.SelectedText(components));
            Assert.True(shape.RelativeComponent < 0); Assert.Same(row, grid.CurrentCell.Item);
            var shapes = ResultTableCopy.SelectedText(components);
            tabs.SelectedIndex = 1; await Idle();
            ((ComboBox)panel.FindName("CurveSelector")).SelectedItem = "实部"; await Idle();
            Assert.Equal("实部", vm.SharedLocalCurve); Assert.Equal(shapes, ResultTableCopy.SelectedText(components));
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage); await Idle();
            Assert.Equal(vm.SelectedSharedMode, grid.CurrentCell.Item); Assert.False(vm.IsDirty);
            vm.NewProject(); await Idle(); Assert.Empty(grid.Items); Assert.Empty(components.Items);
            Assert.False(tabs.IsEnabled); Assert.Empty(gallery.Cards);
        }
        finally { window.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });
}
