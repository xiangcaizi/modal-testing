using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public Task SignalResultTablesCopyFullPrecisionAndSortNumbers(bool quality) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var view = new SignalAnalysisView { DataContext = vm };
        var window = new Window { Content = view, Width = 1000, Height = 760, Left = -10000, Top = -10000, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            Assert.True(await vm.OpenSignalAsync(await files.Record()), vm.ErrorMessage);
            var calibration = vm.SignalCalibration!;
            calibration.SensorType = calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Force); calibration.SensitivityText = "100";
            await vm.AnalyzeSignalAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
            var result = vm.SignalResult!;
            var expected = quality ? new[] { result.Quality!.AbsolutePeakVolts, result.Quality.RangeUsagePercent, result.Quality.MeanVolts,
                result.Quality.AcRmsVolts, result.Quality.NearLimitCount, result.Quality.OverloadCount, result.Quality.H1RangeScreenCount } :
                new[] { result.Statistics.Mean, result.Statistics.Minimum, result.Statistics.Maximum, result.Statistics.PeakToPeak, result.Statistics.Rms, result.Statistics.StandardDeviation };
            await vm.SaveSignalOutputAsync(files.Path("before.csv"), "spectrum");
            window.Show(); ((TabControl)view.FindName("ResultTabs")).SelectedIndex = quality ? 2 : 1; await Idle();
            var table = (DataGrid)view.FindName(quality ? "QualityTable" : "StatisticsTable");
            var rows = table.Items.Cast<SignalStatisticRow>().ToArray();
            var desired = rows.Zip(expected).OrderBy(pair => pair.Second).Select(pair => pair.First.Name).ToArray();
            ClickHeader(table, 1); await Idle();
            Assert.Equal(desired, table.Items.Cast<SignalStatisticRow>().Select(row => row.Name));
            Assert.Equal(DataGridSelectionUnit.Cell, table.SelectionUnit);
            foreach (var row in table.Items.Cast<object>()) foreach (var column in table.Columns) table.SelectedCells.Add(new(row, column));
            Assert.True(ApplicationCommands.Copy.CanExecute(null, table));
            var text = ResultTableCopy.SelectedText(table);
            Assert.StartsWith("指标\t数值\t单位", text);
            foreach (var number in expected) Assert.Contains(number.ToString("R", CultureInfo.InvariantCulture), text);
            ClickHeader(table, 1); await Idle(); Assert.Equal(rows.Length * table.Columns.Count, table.SelectedCells.Count);
            var data = ResultTableCopy.SelectedText(table).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Skip(1)
                .Select(line => double.Parse(line.Split('\t')[1], CultureInfo.InvariantCulture));
            Assert.Equal(expected.OrderDescending(), data);
            table.Columns[2].DisplayIndex = 0; Assert.StartsWith("单位\t指标\t数值", ResultTableCopy.SelectedText(table));
            Assert.Same(result, vm.SignalResult);
            await vm.SaveSignalOutputAsync(files.Path("after.csv"), "spectrum");
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            vm.SelectedSignalChannel = 1; await Idle();
            Assert.Empty(table.Items); Assert.Empty(table.SelectedCells); Assert.False(ApplicationCommands.Copy.CanExecute(null, table));
            await vm.AnalyzeSignalAsync(); await Idle(); Assert.Equal(quality ? 7 : 6, table.Items.Count); Assert.Empty(table.SelectedCells);
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage); await vm.AnalyzeSignalAsync(); await Idle();
            Assert.Equal(quality ? 7 : 6, table.Items.Count); Assert.Empty(table.SelectedCells);
            vm.NewProject(); await Idle(); Assert.Empty(table.Items); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });

    [Fact]
    public Task SignalResultTablesLegacySpectrumPreservesGapsAndNumericalData() => OnDispatcher(async () =>
    {
        var vm = new MainWindowViewModel(new NoHardware()); var view = new SpectraView { DataContext = vm };
        var window = new Window { Content = view, Width = 1000, Height = 760, Left = -10000, Top = -10000, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            await vm.CaptureFixtureAsync(false); vm.AcceptImpactCommand.Execute(null); await vm.ComputeSpectraAsync();
            var result = vm.Spectra!; window.Show(); ((TabControl)view.FindName("SpectralTabs")).SelectedIndex = 1; await Idle();
            var table = (DataGrid)view.FindName("SpectralTable"); Assert.Equal(DataGridSelectionUnit.Cell, table.SelectionUnit);
            var row = table.Items[120]; foreach (var column in table.Columns) table.SelectedCells.Add(new(row, column));
            var text = ResultTableCopy.SelectedText(table); var fields = text.Split(Environment.NewLine)[1].Split('\t');
            Assert.Equal(result.Bins[120].Density.Cross.Imaginary.ToString("R", CultureInfo.InvariantCulture), fields[4]);
            Assert.Equal("", fields[6]); // One average has no meaningful coherence; never copy zero.
            ClickHeader(table, 0); ClickHeader(table, 0); await Idle();
            Assert.Equal(table.Columns.Count, table.SelectedCells.Count); Assert.Equal(text, ResultTableCopy.SelectedText(table));
            Assert.Same(result, vm.Spectra);
            vm.RemovePreTriggerMean = !vm.RemovePreTriggerMean; await Idle();
            Assert.Empty(table.Items); Assert.Empty(table.SelectedCells); Assert.False(ApplicationCommands.Copy.CanExecute(null, table));
            Assert.Equal(0, ((TabControl)view.FindName("SpectralTabs")).SelectedIndex);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });

    private static void ClickHeader(DataGrid table, int column)
    {
        var header = SortChildren(table).OfType<DataGridColumnHeader>().Single(h => h.Column == table.Columns[column]);
        typeof(DataGridColumnHeader).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(header, null);
    }
}
