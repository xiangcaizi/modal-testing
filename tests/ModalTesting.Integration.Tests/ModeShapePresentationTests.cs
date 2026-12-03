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

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData(1, 0)] [InlineData(1, 1)] [InlineData(1, 2)]
    [InlineData(2, 0)] [InlineData(2, 2)]
    public Task ShapeTableAndWholeShapeExportFollowCurrentModel(int path, int kind) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var panel = new CommonCurrentPanel();
        var window = new Window { DataContext = vm, Content = panel, Width = 900, Height = 650,
            Left = -10000, Top = -10000, WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("shape.mtproj"), ModalPlotFixture.Create(path));
            Assert.True(await vm.OpenProjectAsync(files.Path("shape.mtproj")), vm.ErrorMessage);
            if (path == 1 && kind == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            if (path == 1 && kind == 2) await vm.RefineSharedRealAsync();
            if (path == 2 && kind == 2) await vm.FitMatrixDynamicsAsync();
            Assert.False(vm.HasError, vm.ErrorMessage);
            Assert.True(vm.SelectCommonResult((CommonModalResultKind)kind));
            window.Show(); ((TabControl)panel.FindName("ResultTabs")).SelectedIndex = 2; await Idle();
            var grid = (DataGrid)panel.FindName("Components");
            vm.CommonMode = vm.CommonModes.Last(); await Idle();
            var source = vm.CommonCurrent!; var selected = vm.CommonMode!;
            Assert.Contains($"第 {selected.Number} 阶", vm.CommonShapeSummary);
            Assert.Contains(vm.CommonComponents[0].Reference, vm.CommonShapeSummary);
            Assert.Equal(kind == 2 ? "振型分量 φ" : "振型实部 φ", grid.Columns[2].Header);
            Assert.All(grid.Columns.Skip(3), c => Assert.Equal(kind == 2 ? Visibility.Collapsed : Visibility.Visible, c.Visibility));
            grid.SelectedCells.Add(new(grid.Items[0], grid.Columns[2]));
            var copy = ResultTableCopy.SelectedText(grid);
            Assert.Contains(kind == 2 ? "振型分量 φ" : "振型实部 φ", copy);
            Assert.Contains(((CommonModalComponent)grid.Items[0]).Real.ToString("R", CultureInfo.InvariantCulture), copy);
            Assert.True(vm.ExportCommonShapesCommand.CanExecute(null)); vm.ExportCommonShapesCommand.Execute(null);
            Assert.Equal(ExportContent.CommonShapes, vm.SelectedExportContentKind);
            Assert.Equal((CommonModalResultKind)kind, vm.SelectedCommonExportResult.Kind);
            Assert.True(await vm.ExportResultsAsync(files.Path("shape.csv")), vm.ErrorMessage);
            var rows = ExportCsv.Read(await File.ReadAllTextAsync(files.Path("shape.csv")));
            Assert.Equal(source.Components.Count, rows.Count); // Viewing/choosing one row never narrows the export.
            foreach (var c in source.Components)
            {
                var row = rows.Single(r => r.Number("模态序号") == c.Number && r["响应自由度"] == c.Response);
                Assert.Equal(c.Real, row.Number("振型实部 φ")); Assert.Equal(c.Imaginary, row.Number("振型虚部 φ"));
                Assert.Equal(c.Reference, row["归一化参考"]); Assert.Contains("已测自由度", row["坐标约定"]);
                Assert.Equal(kind == 2 ? "实振型" : "相对复振型", row["振型类型"]);
            }
            vm.EnglishDynamicsTable = true;
            Assert.True(await vm.ExportResultsAsync(files.Path("shape-en.csv")), vm.ErrorMessage);
            var en = ExportCsv.Read(await File.ReadAllTextAsync(files.Path("shape-en.csv")));
            Assert.Equal(source.Components[0].Real, en[0].Number("component_real"));
            Assert.Equal(source.Components[0].Reference, en[0]["normalization_reference"]);
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage); await Idle();
            Assert.Equal(source.Components, vm.CommonCurrent!.Components);
            if (kind == 2)
            {
                vm.SelectCommonResult(CommonModalResultKind.Original); await Idle();
                Assert.All(grid.Columns.Skip(3), c => Assert.Equal(Visibility.Visible, c.Visibility));
                Assert.Equal("振型实部 φ", grid.Columns[2].Header);
                vm.SelectCommonResult(CommonModalResultKind.RealModal); await Idle();
                Assert.All(grid.Columns.Skip(3), c => Assert.Equal(Visibility.Collapsed, c.Visibility));
            }
            vm.NewProject(); await Idle(); Assert.Empty(grid.Items); Assert.Empty(vm.CommonShapeSummary);
            Assert.False(vm.ExportCommonShapesCommand.CanExecute(null)); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { window.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });
}
