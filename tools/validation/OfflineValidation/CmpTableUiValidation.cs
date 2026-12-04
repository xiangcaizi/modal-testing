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
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateCmpTables()
    {
        var output = Path.GetFullPath("artifacts/validation/cmp-tables/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm); PrepareOffscreen(window); var images = new List<string>();
        try
        {
            var project = Path.Combine(output, "generated.mtproj");
            await new ProjectStore().SaveFileAsync(project, ModalPlotFixture.Create(0));
            Require(await vm.OpenProjectAsync(project), vm.ErrorMessage); window.Show();
            foreach (var imperial in new[] { false, true })
            {
                var cmp = Path.Combine(output, imperial ? "generated-imperial.cmp" : "generated-metric.cmp");
                await File.WriteAllTextAsync(cmp, CmpTableFixture.Text(imperial));
                await vm.ImportCmpAsync(cmp, _ => null); Require(!vm.HasError, vm.ErrorMessage); await Idle();
                var view = Descendants(window).OfType<ModalParametersView>().Single();
                var tabs = (TabControl)view.FindName("ReferenceTabs");
                for (var tab = 0; tab < 3; tab++)
                {
                    tabs.SelectedIndex = tab; await Idle();
                    var table = Descendants(view).OfType<DataGrid>().Single();
                    var copy = Descendants(view).OfType<Button>().Single(b => Equals(b.Content, "复制选区"));
                    Require(!ApplicationCommands.Copy.CanExecute(null, table), "Empty CMP selection can copy");
                    var rows = table.Items.Cast<object>().ToArray();
                    foreach (var row in rows) foreach (var column in table.Columns) table.SelectedCells.Add(new(row, column));
                    CommandManager.InvalidateRequerySuggested(); await Idle();
                    Require(copy.IsEnabled && ApplicationCommands.Copy.CanExecute(null, table), "CMP copy action unavailable");
                    var copied = ResultTableCopy.SelectedText(table);
                    Require(copied.Split(Environment.NewLine)[0].Contains(table.Columns[0].Header.ToString()!), "CMP copy lacks header");
                    Require(!copied.Contains("—"), "Missing CMP parameters copied as a number-like placeholder");
                    await File.WriteAllTextAsync(Path.Combine(output, $"{imperial}-{tab}-copy.tsv"), copied);
                    var header = Descendants(table).OfType<DataGridColumnHeader>().Single(h => h.Column == table.Columns[0]);
                    var click = typeof(DataGridColumnHeader).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                    click.Invoke(header, null); await Idle(); click.Invoke(header, null); await Idle();
                    var lastNumber = rows.Max(r => r is ModalParameterRow p ? p.Number : ((ModalShapeRow)r).PointNumber);
                    Require((table.Items[0] is ModalParameterRow parameter ? parameter.Number : ((ModalShapeRow)table.Items[0]).PointNumber) == lastNumber,
                        "CMP header did not sort");
                    Require(table.SelectedCells.Count == rows.Length * table.Columns.Count, "CMP sort lost selected cells");
                    foreach (var width in new[] { 1200, 760 })
                    {
                        var shot = Path.Combine(output, $"cmp-{imperial}-{tab}-{width}.png");
                        await RenderVersionWindow(window, shot, width, width == 760 ? 600 : 820); images.Add(shot);
                        var columnHeader = Descendants(table).OfType<DataGridColumnHeader>().First(h => h.Column is not null);
                        Require(table.ActualHeight - columnHeader.ActualHeight >= 2 * table.RowHeight,
                            "Compact CMP table has insufficient space for two data rows");
                    }
                    table.SelectedCells.Clear();
                }
                tabs.SelectedIndex = 2; await Idle();
                ((ComboBox)view.FindName("ShapeModeSelector")).SelectedItem = vm.ModalRows[1]; await Idle();
                tabs.SelectedIndex = 0; await Idle();
                Require(Equals(((DataGrid)view.FindName("SiParameters")).CurrentCell.Item, vm.ModalRows[1]), "CMP shape selector did not focus parameter row");
                Require(await vm.SaveProjectAsync(project) && await vm.OpenProjectAsync(project), vm.ErrorMessage); vm.SelectedTab = 3; await Idle();
                Require(vm.SelectedMode?.Number == 2 && !vm.IsDirty, "CMP reopen lost selected mode or changed project");
                vm.SelectedTab = 2; await Idle(); vm.SelectedTab = 3; await Idle();
                Require(vm.SelectedMode?.Number == 2, "Leaving CMP page changed selected mode");
            }
            vm.NewProject(); vm.SelectedTab = 3; await Idle();
            Require(!vm.HasModalData, "Empty project retains reference data");
            var empty = Path.Combine(output, "cmp-empty-760.png"); await RenderVersionWindow(window, empty, 760, 600); images.Add(empty);
            Require(hardware.Calls == 0, "Hardware used"); Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", HardwareCalls = hardware.Calls,
                BindingErrors = errors.Messages, Screenshots = images, SystemClipboardModified = false, Source = "generated CMP only" }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("CMP table UI passed: " + output);
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    }
}
