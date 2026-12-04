using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

internal static partial class Program
{
    private static async Task ValidateSignalResultTables()
    {
        var output = Path.GetFullPath("artifacts/validation/signal-result-tables/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm); PrepareOffscreen(window); var images = new List<string>();
        try
        {
            await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, "workspace.json"));
            Require(await vm.OpenSignalAsync(await ManualSignal(Path.Combine(output, "generated.mtsignal"), false)), vm.ErrorMessage);
            await vm.AnalyzeSignalAsync(); Require(!vm.HasError, vm.ErrorMessage); vm.SelectedTab = 10; window.Show(); await Idle();
            var view = Descendants(window).OfType<SignalAnalysisView>().Single();
            var tabs = (TabControl)view.FindName("ResultTabs");
            foreach (var (name, tab) in new[] { ("StatisticsTable", 1), ("QualityTable", 2) })
            {
                tabs.SelectedIndex = tab; await Idle();
                var table = (DataGrid)view.FindName(name);
                await CheckTable(table, name, 1);
                Require(table.Items.Cast<SignalStatisticRow>().Select(r => r.SortValue).SequenceEqual(table.Items.Cast<SignalStatisticRow>().Select(r => r.SortValue).OrderDescending()), "Signal table sort is not numerical");
            }
            vm.SelectedSignalChannel = 1; await Idle();
            foreach (var name in new[] { "StatisticsTable", "QualityTable" })
            {
                var table = (DataGrid)view.FindName(name);
                Require(table.Items.Count == 0 && table.SelectedCells.Count == 0 && !ApplicationCommands.Copy.CanExecute(null, table), "Invalidated signal table retains results or selection");
            }
            await Capture("signal-empty");
            vm.NewProject(); await vm.CaptureFixtureAsync(false); vm.AcceptImpactCommand.Execute(null); await vm.ComputeSpectraAsync();
            vm.SelectedFrequencySourceKind = FrequencySourceKind.LegacyImpacts; vm.SelectedTab = 4; await Idle();
            var legacy = Descendants(window).OfType<SpectraView>().Single(v => v.IsVisible);
            ((TabControl)legacy.FindName("SpectralTabs")).SelectedIndex = 1; await Idle();
            await CheckTable((DataGrid)legacy.FindName("SpectralTable"), "SpectralTable", 0);
            Require(hardware.Calls == 0, "Hardware used"); Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", HardwareCalls = hardware.Calls,
                BindingErrors = errors.Messages, Screenshots = images, SystemClipboardModified = false, Source = "generated signal and impact fixtures only" }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal result table UI passed: " + output);
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        async Task CheckTable(DataGrid table, string name, int sortColumn)
        {
            Require(table.SelectionUnit == DataGridSelectionUnit.Cell && table.Items.Count > 0, "Signal table has incorrect selection mode or no data");
            Require(!ApplicationCommands.Copy.CanExecute(null, table), "Empty selection can copy");
            foreach (var row in table.Items.Cast<object>().Take(6)) foreach (var column in table.Columns) table.SelectedCells.Add(new(row, column));
            var count = table.SelectedCells.Count; CommandManager.InvalidateRequerySuggested(); await Idle();
            var copy = Descendants(window).OfType<Button>().Single(b => b.IsVisible && b.Command == ApplicationCommands.Copy && b.CommandTarget == table);
            Require(copy.IsEnabled && ApplicationCommands.Copy.CanExecute(null, table), "Copy unavailable");
            var header = Descendants(table).OfType<DataGridColumnHeader>().Single(h => h.Column == table.Columns[sortColumn]);
            var click = typeof(DataGridColumnHeader).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            click.Invoke(header, null); await Idle(); click.Invoke(header, null); await Idle();
            Require(table.SelectedCells.Count == count, "Header sort lost selection");
            await File.WriteAllTextAsync(Path.Combine(output, name + "-copy.tsv"), ResultTableCopy.SelectedText(table));
            await Capture(name);
            if (name == "SpectralTable")
            {
                var shownHeader = Descendants(table).OfType<DataGridColumnHeader>().First(h => h.Column is not null);
                Require(table.ActualHeight - shownHeader.ActualHeight - SystemParameters.HorizontalScrollBarHeight >= 2 * table.RowHeight,
                    "Compact spectrum table has insufficient space for two data rows");
            }
        }
        async Task Capture(string name)
        {
            foreach (var width in new[] { 1200, 760 })
            { var path = Path.Combine(output, $"{name}-{width}.png"); await RenderVersionWindow(window, path, width, width == 760 ? 600 : 820); images.Add(path); }
        }
    }
}
