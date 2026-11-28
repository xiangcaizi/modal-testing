using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Annotations;

internal static partial class Program
{
    private static async Task ValidateCommonPresentation(MainWindowViewModel vm, Window owner, CommonCurrentPanel panel, string output, string prefix, List<string> images)
    {
        var tabs = (TabControl)panel.FindName("ResultTabs"); tabs.SelectedIndex = 0;
        var grid = (DataGrid)panel.FindName("Parameters");
        grid.CurrentCell = new(vm.CommonModes.Last(), grid.Columns[1]);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(vm.CommonModeKey == vm.CommonModes.Last().Key, "Current table cell does not select the modal marker");
        grid.SelectAllCells(); var copied = ResultTableCopy.SelectedText(grid);
        await File.WriteAllTextAsync(Path.Combine(output, prefix + "-copied-parameters.tsv"), copied);
        var cells = copied.TrimEnd('\r', '\n').Split('\n').Select(line => line.TrimEnd('\r').Split('\t')).ToArray();
        var headers = cells[0]; Require(cells.Length == vm.CommonModes.Count + 1, "Copy omitted parameter rows");
        Require(headers.Length == (vm.CommonHasMass ? 7 : 3), "Copy contains hidden or missing parameter columns");
        Require(vm.PrepareCommonExport(), "Parameter export unavailable");
        var csvPath = Path.Combine(output, prefix + "-copy-check.csv"); Require(await vm.ExportResultsAsync(csvPath), vm.ErrorMessage);
        var csv = ExportCsv.Read(await File.ReadAllTextAsync(csvPath)); vm.SelectedTab = 7;
        for (var i = 0; i < vm.CommonModes.Count; i++)
        {
            double Cell(string name) => double.Parse(cells[i + 1][Array.IndexOf(headers, name)], CultureInfo.InvariantCulture);
            Require(Cell("频率 Hz") == csv[i].Number("频率 Hz") && Cell("阻尼 %") == csv[i].Number("阻尼 %"), "Copied frequencies/damping differ from CSV");
            if (vm.CommonHasMass)
            {
                Require(Cell("质量 m (kg)") == csv[i].Number("测点等效质量 kg") && Cell("阻尼 c (N·s/m)") == csv[i].Number("阻尼系数 N·s/m") && Cell("刚度 k (N/m)") == csv[i].Number("刚度 N/m"), "Copied m/c/k lost precision or changed source");
                Require(cells[i + 1][Array.IndexOf(headers, "归一化参考")] == csv[i]["参考自由度"], "Copied normalization differs from export");
            }
        }
        // Select only a rectangular subset; no changes to the user's system clipboard.
        grid.UnselectAllCells();
        foreach (var item in grid.Items.Cast<object>().Take(2)) foreach (var column in grid.Columns.Skip(1).Take(2)) grid.SelectedCells.Add(new(item, column));
        var subset = ResultTableCopy.SelectedText(grid).TrimEnd('\r', '\n').Split('\n');
        Require(subset.Length == 3 && subset.All(row => row.Split('\t').Length == 2), "Cell-range copy includes unselected columns");
        tabs.SelectedIndex = 2; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var componentGrid = (DataGrid)panel.FindName("Components"); componentGrid.SelectAllCells();
        var componentText = ResultTableCopy.SelectedText(componentGrid); Require(componentText.Contains("归一化参考"), "Component copy missing normalization");
        await File.WriteAllTextAsync(Path.Combine(output, prefix + "-copied-components.tsv"), componentText);

        var linked = new ModalComparisonWindow(new CommonComparisonModel(vm)) { Owner = owner }; PrepareOffscreen(linked); linked.Show();
        try
        {
            foreach (var (width, height) in new[] { (1280, 900), (960, 700), (760, 600) })
            {
                var path = Path.Combine(output, prefix + "-linked-" + width + ".png");
                await RenderVersionWindow(linked, path, width, height); images.Add(path);
                Require(Descendants(linked).OfType<UniformGrid>().Single().Columns == (width >= 1000 ? 2 : 1), "Chart grid did not adapt to window width");
                Require(linked.Model.Cards.Count == vm.CommonChannels.Count, "Gallery omitted FRFs");
                var modeSelector = (ComboBox)linked.FindName("SelectedMode");
                Require(modeSelector.SelectedIndex >= 0 && Descendants(modeSelector).OfType<TextBlock>().Any(t => t.IsVisible && t.Text == linked.Model.SelectedMode?.Label), "Common mode selector is blank");
            }
            var first = linked.Model.Cards[0].Primary; var low = vm.CommonCurrent!.MinimumHz; var high = vm.CommonCurrent.MaximumHz;
            var start = low + .2 * (high - low); var end = low + .5 * (high - low);
            first.Axes[0].Zoom(start, end); first.InvalidatePlot(false);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var selector = (ComboBox)linked.FindName("SelectedMode"); selector.SelectedValue = vm.CommonModes[0].Key;
            Require(vm.CommonModeKey == vm.CommonModes[0].Key, "Gallery selector did not update the parameter selection");
            foreach (var card in linked.Model.Cards)
                foreach (var plot in new[] { card.Primary, card.Phase! })
                {
                    ((IPlotModel)plot).Update(true);
                    Require(Math.Abs(plot.Axes[0].ActualMinimum - start) < 1e-9 && Math.Abs(plot.Axes[0].ActualMaximum - end) < 1e-9, "Rendered chart frequency range is not linked");
                    Require(plot.Annotations.OfType<LineAnnotation>().Single().X == vm.CommonMode!.FrequencyHz, "Rendered chart uses a stale modal marker");
                }
            var zoomPath = Path.Combine(output, prefix + "-linked-zoom.png"); await RenderVersionWindow(linked, zoomPath, 1280, 900); images.Add(zoomPath);
            var selected = vm.SelectedCommonResult.Kind; Require(vm.SelectCommonResult(CommonModalResultKind.Original), "Original result unavailable");
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Require(grid.Columns.Count(c => c.Visibility == Visibility.Visible) == 3, "Mass columns shown for complex model");
            Require(linked.Model.Cards.All(c => c.Primary.Series[1].Title == "原重构"), "Open gallery retained old result curves");
            Require(vm.SelectCommonResult(selected), "Refined result did not restore");
            linked.Model.Presentation = "实部"; Require(linked.Model.Cards.All(c => !c.HasPhase), "Single-form view retained phase charts");
            linked.Model.ResetCommand.Execute(null);
        }
        finally { linked.Close(); }
        tabs.SelectedIndex = 0;
    }
}
