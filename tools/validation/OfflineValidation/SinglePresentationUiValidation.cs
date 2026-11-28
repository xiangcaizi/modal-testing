using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.TestSupport;
using ModalTesting.Storage.Exports;
using OxyPlot;
using OxyPlot.Annotations;

internal static partial class Program
{
    private static async Task ValidateSinglePresentation(MainWindowViewModel vm, Window owner, ModalAnalysisView view, string output, List<string> images)
    {
        var selected = vm.SelectedSingleModalResultKind;
        var grid = (DataGrid)view.FindName("CurrentParametersTable");
        var selector = Descendants(view).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "当前模态结果");
        var linked = new ModalComparisonWindow(new SingleComparisonModel(vm)) { Owner = owner }; PrepareOffscreen(linked); linked.Show();
        try
        {
            var resultSelector = Descendants(linked).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "联动窗口当前结果");
            foreach (var kind in new[] { SingleModalResultKind.Original, SingleModalResultKind.ComplexRefinement, SingleModalResultKind.RealModal })
            {
                Require(vm.PrepareCurrentDynamicsExport(), "Export preparation failed"); vm.SelectedExportContentKind = ExportContent.DynamicsComparison;
                resultSelector.SelectedValue = kind.ToString();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Require(vm.SelectedExportContentKind == ExportContent.DynamicsComparison, "Viewer changed prepared curves into parameters");
                var exportSelector = (ComboBox)Descendants(owner).OfType<ExportView>().Single().FindName("DynamicsResultSelector");
                Require(Descendants(exportSelector).OfType<TextBlock>().Any(t => t.IsVisible && t.Text == vm.SelectedSingleModalResult.Label), "Export result label did not follow viewer");
                vm.SelectedTab = 2; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Require(vm.SelectedSingleModalResultKind == kind && Equals(selector.SelectedValue, kind), "Viewer and main result choice disagree");
                foreach (var combo in new[] { selector, resultSelector })
                {
                    combo.UpdateLayout();
                    Require(combo.SelectedIndex >= 0 && Descendants(combo).OfType<TextBlock>().Any(t => t.IsVisible && t.Text == vm.SelectedSingleModalResult.Label), "Current result label is blank or stale");
                }
                grid.CurrentCell = new(grid.Items[grid.Items.Count - 1], grid.Columns[1]);
                Require(vm.SelectedEquivalentParameter?.Number == vm.CurrentEquivalentParameters.Last().Number, "Single table did not select the marked mode");
                grid.SelectAllCells(); var payload = ResultTableCopy.SelectedText(grid);
                await File.WriteAllTextAsync(Path.Combine(output, "single-" + kind + "-copied.tsv"), payload);
                var rows = payload.TrimEnd('\r', '\n').Split('\n').Select(r => r.TrimEnd('\r').Split('\t')).ToArray();
                Require(rows.Length == vm.CurrentEquivalentParameters.Count + 1 && rows[0].Length == 6, "Single table copy omitted cells");
                Require(vm.PrepareCurrentDynamicsExport(), "Single table export unavailable");
                var path = Path.Combine(output, "single-" + kind + "-copy-check.csv");
                Require(await vm.ExportResultsAsync(path), vm.ErrorMessage); vm.SelectedTab = 2;
                var csv = ExportCsv.Read(await File.ReadAllTextAsync(path));
                for (var i = 0; i < csv.Count; i++)
                {
                    Require(double.Parse(rows[i + 1][1], CultureInfo.InvariantCulture) == csv[i].Number("固有频率 (Hz)"), "Single copied frequency differs from export");
                    Require(double.Parse(rows[i + 1][2], CultureInfo.InvariantCulture) == 100 * csv[i].Number("阻尼比 (无量纲)"), "Single copied damping differs from export");
                    foreach (var (index, header) in new[] { (3, "等效质量 m (kg)"), (4, "等效阻尼 c (N·s/m)"), (5, "等效刚度 k (N/m)") })
                        Require(csv[i][header] == "" ? rows[i + 1][index] == "" : double.Parse(rows[i + 1][index], CultureInfo.InvariantCulture) == csv[i].Number(header), "Single copied m/c/k lost precision, sign or null semantics");
                }
                var image = Path.Combine(output, "single-linked-" + kind + ".png");
                await RenderVersionWindow(linked, image, 1200, 820); images.Add(image);
                Require(Descendants(linked).OfType<UniformGrid>().Single().Columns == 1, "Single FRF wasted half the chart width");
                var modeSelector = (ComboBox)linked.FindName("SelectedMode");
                Require(modeSelector.SelectedIndex >= 0 && Descendants(modeSelector).OfType<TextBlock>().Any(t => t.IsVisible && t.Text.Contains("Hz")), $"Mode selector is visibly blank: {kind}, index {modeSelector.SelectedIndex}, key {modeSelector.SelectedValue}, model {linked.Model.SelectedModeKey}, text {string.Join("/", Descendants(modeSelector).OfType<TextBlock>().Select(t => t.Text))}");
            }
            grid.UnselectAllCells();
            foreach (var item in grid.Items.Cast<object>().Take(2)) foreach (var column in grid.Columns.Skip(1).Take(2)) grid.SelectedCells.Add(new(item, column));
            var subset = ResultTableCopy.SelectedText(grid).TrimEnd('\r', '\n').Split('\n');
            Require(subset.Length == 3 && subset.All(r => r.Split('\t').Length == 2), "Single range copy includes unselected cells");
            linked.Model.Cards[0].Phase!.Axes[0].Zoom(26, 31);
            ((ComboBox)linked.FindName("SelectedMode")).SelectedValue = vm.CurrentModalParameters[0].PoleKey;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Require(vm.SelectedEquivalentParameter?.Number == 1 && ((SingleFrfParameter)grid.CurrentCell.Item).Number == 1, "Viewer mode selection did not return to table");
            foreach (var plot in new[] { linked.Model.Cards[0].Primary, linked.Model.Cards[0].Phase! })
            {
                ((IPlotModel)plot).Update(true);
                Require(plot.Axes[0].ActualMinimum == 26 && plot.Axes[0].ActualMaximum == 31, "Single amplitude and phase zoom diverged");
                Require(plot.Annotations.OfType<LineAnnotation>().Single().X == vm.SelectedEquivalentParameter!.FrequencyHz, "Single modal marker is stale");
            }
            foreach (var (width, height) in new[] { (960, 700), (760, 600), (720, 540) })
            {
                var image = Path.Combine(output, "single-linked-zoom-" + width + ".png"); await RenderVersionWindow(linked, image, width, height); images.Add(image);
                var phaseView = Descendants(linked).OfType<OxyPlot.Wpf.PlotView>().Single(p => ReferenceEquals(p.Model, linked.Model.Cards[0].Phase));
                var root = (FrameworkElement)linked.Content;
                Require(phaseView.TransformToAncestor(root).Transform(new Point()).Y + phaseView.ActualHeight <= root.ActualHeight - 45, "Single phase chart requires scrolling at a supported window size");
            }
            linked.Model.ResetCommand.Execute(null); linked.Model.Presentation = "虚部";
            Require(!linked.Model.Cards[0].HasPhase, "Single-form view retains phase chart");
            var candidate = vm.AdvancedRows.First(); candidate.Included = !candidate.Included;
            vm.AdvancedHighOrder = "unfinished"; vm.RealModalBoundRows[0].MinimumHz = "pending";
            Require(vm.ClearRealModalCommand.CanExecute(null), "Pending edits block removing a calculated fit");
            vm.ClearRealModalCommand.Execute(null); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Require(linked.Model.SelectedResultKey == vm.AdvancedModal!.CurrentResult.ToString(), "Open viewer retained removed result");
            Require(vm.SingleSelectionPending && vm.AdvancedHighOrder == "unfinished" && vm.RealModalBoundRows[0].MinimumHz == "pending", "Removal lost single analysis drafts");
        }
        finally { linked.Close(); }
        vm.SelectedSingleModalResultKind = selected;
    }
}
