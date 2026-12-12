using System.IO;
using System.Windows;
using System.Windows.Controls;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory] [InlineData(0)] [InlineData(1)]
    public Task ChainTrendReadoutUsesOnlyScannedOrders(int method) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            await OpenTrend(vm, files, method); var plot = vm.SingleChainTrendPlot!;
            _ = new SvgExporter { Width = 650, Height = 420 }.ExportToString(plot);
            foreach (var line in plot.Series.OfType<LineSeries>())
            {
                var known = vm.SingleChainRows.Select(r => new DataPoint(r.Pole.Order, line.YAxisKey == "frequency" ? r.Pole.FrequencyHz : r.Pole.DampingPercent)).ToArray();
                Assert.Equal(known, line.Points);
                for (var i = 1; i < line.Points.Count; i++)
                {
                    var a = line.Transform(line.Points[i - 1]); var b = line.Transform(line.Points[i]);
                    var mouse = new ScreenPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2);
                    var hit = line.GetNearestPoint(mouse, true) ?? line.GetNearestPoint(mouse, false);
                    Assert.NotNull(hit); Assert.Contains(hit.DataPoint, known);
                    Assert.Contains("模型阶次:", hit.Text); Assert.Contains(line.YAxisKey == "frequency" ? "Hz" : "%", hit.Text);
                }
            }
            Assert.False(vm.IsDirty);
        }
        finally { vm.DisposeSignals(); }
    });

    [Theory] [InlineData(0)] [InlineData(1)]
    public Task ChainTrendFocusReadoutMatchesSelectedCandidate(int method) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            await OpenTrend(vm, files, method);
            foreach (var row in vm.SingleChainRows.ToArray())
            {
                vm.AdvancedCandidate = row; var plot = vm.SingleChainTrendPlot!;
                _ = new SvgExporter { Width = 650, Height = 420 }.ExportToString(plot);
                foreach (var series in plot.Series.OfType<ScatterSeries>())
                {
                    var p = Assert.Single(series.Points); Assert.Equal(row.Pole.Order, p.X);
                    Assert.Equal(series.YAxisKey == "frequency" ? row.Pole.FrequencyHz : row.Pole.DampingPercent, p.Y);
                    var hit = series.GetNearestPoint(series.Transform(p.X, p.Y), false)!;
                    Assert.Contains("当前查看", hit.Text); Assert.Contains("模型阶次:", hit.Text);
                    Assert.Contains(series.YAxisKey == "frequency" ? "频率:" : "阻尼:", hit.Text);
                    Assert.Contains(series.YAxisKey == "frequency" ? "Hz" : "%", hit.Text);
                }
            }
        }
        finally { vm.DisposeSignals(); }
    });

    [Theory] [InlineData(0)] [InlineData(1)]
    public Task ChainTrendAxesDistinguishSmallChanges(int method) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            await OpenTrend(vm, files, method); var plot = vm.SingleChainTrendPlot!;
            foreach (var key in new[] { "frequency", "damping" })
            {
                var axis = plot.Axes.Single(a => a.Key == key); axis.Zoom(60.12345678, 60.12345679);
                _ = new SvgExporter { Width = 650, Height = 420 }.ExportToString(plot);
                axis.GetTickValues(out var labels, out _, out _);
                var visible = labels.Where(v => v >= axis.ActualMinimum && v <= axis.ActualMaximum).ToArray();
                Assert.True(visible.Length > 1); Assert.Equal(visible.Length, visible.Select(axis.FormatValue).Distinct().Count());
            }
        }
        finally { vm.DisposeSignals(); }
    });

    [Theory] [InlineData(0)] [InlineData(1)]
    public Task ChainTrendAndLocalResetPreserveSelectionAndSavedOutput(int method) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        SingleCandidateInspectorWindow? window = null;
        try
        {
            await OpenTrend(vm, files, method); var result = vm.AdvancedModal; var selected = vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToArray();
            var before = await StabilityExport(vm, method, files.Path("before.csv"));
            window = new(vm) { ShowActivated = false, ShowInTaskbar = false, Left = -32000, Top = -32000, WindowStartupLocation = WindowStartupLocation.Manual };
            window.Show(); var tabs = (TabControl)window.FindName("InspectorTabs");
            foreach (var local in new[] { true, false })
            {
                tabs.SelectedIndex = local ? 0 : 1;
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle); window.UpdateLayout();
                var plot = local ? vm.SingleChainLocalPlot! : vm.SingleChainTrendPlot!; Assert.NotNull(plot);
                var points = plot.Series.OfType<LineSeries>().SelectMany(s => s.Points).ToArray();
                foreach (var axis in plot.Axes) axis.Zoom(12.3, 12.4);
                typeof(MainWindowViewModel).GetProperty(nameof(vm.IsBusy))!.SetValue(vm, true);
                var reset = Assert.IsType<Button>(window.FindName(local ? "ResetLocalZoom" : "ResetTrendZoom"));
                Assert.True(reset.IsEnabled); reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                _ = new SvgExporter { Width = 650, Height = 420 }.ExportToString(plot);
                Assert.All(plot.Axes, a => Assert.True(a.ActualMinimum != 12.3 || a.ActualMaximum != 12.4));
                Assert.Equal(points, plot.Series.OfType<LineSeries>().SelectMany(s => s.Points));
                typeof(MainWindowViewModel).GetProperty(nameof(vm.IsBusy))!.SetValue(vm, false);
            }
            Assert.Same(result, vm.AdvancedModal); Assert.Equal(selected, vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key));
            Assert.False(vm.IsDirty); Assert.Equal(before, await StabilityExport(vm, method, files.Path("after.csv")));
            vm.NewProject(); await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Assert.False(((Button)window.FindName("ResetLocalZoom")).IsEnabled); Assert.False(((Button)window.FindName("ResetTrendZoom")).IsEnabled);
            window.Close(); window = null;
            Assert.True(await vm.OpenProjectAsync(files.Path("trend.mtproj")));
            Assert.True(await vm.SaveProjectAsync(files.Path("reopen.mtproj"))); Assert.True(await vm.OpenProjectAsync(files.Path("reopen.mtproj")));
            Assert.Equal(before, await StabilityExport(vm, method, files.Path("reopen.csv"))); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { window?.Close(); typeof(MainWindowViewModel).GetProperty(nameof(vm.IsBusy))!.SetValue(vm, false); vm.DisposeSignals(); }
    });

    private static async Task OpenTrend(MainWindowViewModel vm, Files files, int method)
    {
        var path = files.Path("trend.mtproj"); await new ProjectStore().SaveFileAsync(path, StabilityReadoutFixture.Create(method));
        Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
        await vm.ReviewSingleCandidatesAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.True(await vm.SaveProjectAsync(path)); Assert.True(await vm.OpenProjectAsync(path));
        vm.AdvancedCandidate = vm.AdvancedRows.GroupBy(r => r.ChainKey).OrderByDescending(g => g.Count()).First().Last();
        Assert.True(vm.SingleChainRows.Count > 1);
    }
}
