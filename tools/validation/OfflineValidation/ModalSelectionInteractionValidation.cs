using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Wpf;

internal static partial class Program
{
    private static async Task ValidateModalSelectionInteractions()
    {
        var output = Path.GetFullPath("artifacts/validation/modal-selection-interaction/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -32000, Top = -32000, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Width = 1200, Height = 820 };
        var images = new List<string>();
        try
        {
            window.Show();
            foreach (var module in new[] { 0, 1, 2 })
            {
                var name = module == 0 ? "single" : module == 1 ? "shared" : "matrix";
                var path = Path.Combine(output, name + ".mtproj");
                await new ProjectStore().SaveFileAsync(path, module == 2 ? ModalSelectionFixture.Matrix() : ModalSelectionFixture.SingleOrShared(module == 1, "close"));
                Require(await vm.OpenProjectAsync(path), vm.ErrorMessage);
                vm.SelectedTab = module == 0 ? 2 : 7; if (module != 0) vm.CommonWorkflowStep = 1;
                vm.SingleCandidateAllOrders = vm.SharedCandidateAllOrders = true;
                vm.SingleCandidateFilter = vm.SharedCandidateFilter = "全部";
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
                FrameworkElement view = module == 0 ? Descendants(window).OfType<ModalAnalysisView>().Single()
                    : module == 1 ? Descendants(window).OfType<AdvancedSharedPanel>().Single() : Descendants(window).OfType<PolyreferencePanel>().Single();
                var plot = (PlotView)view.FindName("StabilityPlot");
                var grid = (DataGrid)view.FindName(module == 0 ? "AdvancedPoles" : "Candidates");
                var list = (Expander)view.FindName("CandidateListPanel");
                Require(list.IsExpanded, "Candidate list must start consistently expanded");
                var siblings = ((Panel)list.Parent).Children.Cast<FrameworkElement>().ToArray();
                Require(Array.IndexOf(siblings, list) == Array.IndexOf(siblings, plot) + 1,
                    "Candidate list must immediately follow the stability plot in every module");
                Require(grid.Columns[0] is DataGridTemplateColumn && grid.RowHeight == 40, "Candidate checkbox/layout differs across modules");
                Require(grid.Columns.Take(4).Select(c => c.Header?.ToString()).SequenceEqual(
                    new[] { "选入", "频率 Hz", "阻尼 %", module == 2 ? "次数" : "阶次" }), "Candidate column order differs across modules");
                object row = module == 2 ? vm.PolyCandidates.First(r => !r.Pole.RepeatedCluster)
                    : (module == 1 ? vm.SharedAdvancedRows : vm.AdvancedRows)[0];
                double frequency = row is AdvancedPoleRow a ? a.Pole.FrequencyHz : ((PolyreferenceCandidateRow)row).Pole.FrequencyHz;
                double order = row is AdvancedPoleRow b ? b.Pole.Order : ((PolyreferenceCandidateRow)row).Pole.Degree;
                var included = row.GetType().GetProperty("Included")!;
                included.SetValue(row, false);
                foreach (var size in new[] { (1200d, 820d), (760d, 600d) })
                {
                    window.Width = size.Item1; window.Height = size.Item2;
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
                    plot.BringIntoView(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
                    var x = plot.Model.Axes.First(axis => axis.Position == AxisPosition.Bottom);
                    var y = plot.Model.Axes.First(axis => axis.Position == AxisPosition.Left);
                    var point = new Point(x.Transform(frequency), y.Transform(order));
                    var action = view.GetType().GetMethod("TogglePoleAt", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    bool Click(Point? start, Point end) => (bool)action.Invoke(view, [start, end])!;
                    var scrolls = Descendants(window).OfType<ScrollViewer>().Where(s => s.IsVisible && s.Name != "DG_ScrollViewer").ToDictionary(s => s, s => s.VerticalOffset);
                    Require(Click(point, point) && (bool)included.GetValue(row)!, "Chart click did not include candidate");
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
                    Require(ReferenceEquals(grid.SelectedItem, row), "Chart and row focus are not synchronized");
                    Require(scrolls.All(p => Math.Abs(p.Key.VerticalOffset - p.Value) < 1), "Chart selection moved the reading position");
                    Require(!Click(new Point(point.X - 15, point.Y), point) && (bool)included.GetValue(row)!, "Dragging toggled a candidate");
                    Require(!Click(null, point), "A release without a press toggled a candidate");
                    Require(!Click(new(-20, -20), new(-20, -20)), "A click outside the plot toggled a candidate");
                    var shot = Path.Combine(output, $"{name}-{(int)size.Item1}.png");
                    await RenderVersionWindow(window, shot, (int)size.Item1, (int)size.Item2); images.Add(shot);
                    var legend = plot.Model.Legends.Single();
                    Require(plot.Model.IsLegendVisible && legend.LegendPlacement == LegendPlacement.Outside && legend.LegendArea.Height > 0,
                        "Stability legend is missing");
                    Require(legend.LegendArea.Left >= -1 && legend.LegendArea.Right <= plot.ActualWidth + 1 &&
                        legend.LegendArea.Bottom <= plot.Model.PlotArea.Top + 1 && plot.Model.PlotArea.Height >= 100,
                        "Stability legend clips or overlaps the plotting area");
                    var legendPoint = new Point(legend.LegendArea.Center.X, legend.LegendArea.Center.Y);
                    Require(!Click(legendPoint, legendPoint), "Legend click changed pole selection");
                    var chartShot = Path.Combine(output, $"{name}-chart-{(int)size.Item1}.png");
                    var visual = new System.Windows.Media.DrawingVisual();
                    using (var draw = visual.RenderOpen())
                        draw.DrawRectangle(new System.Windows.Media.VisualBrush(plot), null, new Rect(0, 0, plot.ActualWidth, plot.ActualHeight));
                    var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(plot.ActualWidth),
                        (int)Math.Ceiling(plot.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    bitmap.Render(visual);
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                    using (var stream = File.Create(chartShot)) encoder.Save(stream);
                    images.Add(chartShot);
                    Require(Click(point, point) && !(bool)included.GetValue(row)!, "Second chart click did not remove candidate");
                }
                window.Width = 1200; window.Height = 820;
                grid.BringIntoView(); grid.ScrollIntoView(row, grid.Columns[0]); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
                var content = grid.Columns[0].GetCellContent(row);
                var check = content as CheckBox ?? Descendants(content).OfType<CheckBox>().Single();
                Require(check.IsEnabled && check.Focusable && AutomationProperties.GetName(check).Contains("Hz"), "Checkbox is not keyboard/automation accessible");
                var peer = new CheckBoxAutomationPeer(check);
                ((IToggleProvider)peer.GetPattern(PatternInterface.Toggle)).Toggle();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Require((bool)included.GetValue(row)!, "One checkbox toggle did not update the candidate");
                var keys = module == 2 ? vm.PolyCandidates.Where(r => r.Included).Select(r => r.Pole.Key).ToArray()
                    : (module == 1 ? vm.SharedAdvancedRows : vm.AdvancedRows).Where(r => r.Included).Select(r => r.Pole.Key).ToArray();
                grid.SelectedItem = grid.Items.Cast<object>().First(r => !ReferenceEquals(r, row));
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Require(keys.SequenceEqual(module == 2 ? vm.PolyCandidates.Where(r => r.Included).Select(r => r.Pole.Key)
                    : (module == 1 ? vm.SharedAdvancedRows : vm.AdvancedRows).Where(r => r.Included).Select(r => r.Pole.Key)), "Row preview changed calculation selection");
                Require(!vm.IsDirty, "Candidate selection changed a committed result");
                var tableShot = Path.Combine(output, name + "-candidates.png");
                await RenderVersionWindow(window, tableShot, 1200, 820); images.Add(tableShot);
                if (module == 2)
                {
                    var groups = (Expander)view.FindName("GroupSection"); groups.IsExpanded = true;
                    var groupTable = (DataGrid)view.FindName("GroupTable"); groupTable.BringIntoView();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
                    Require(groupTable.Columns[0].Header?.ToString() == "次数", "Repeated group degree is missing");
                    var groupShot = Path.Combine(output, "matrix-groups.png");
                    await RenderVersionWindow(window, groupShot, 1200, 820); images.Add(groupShot);
                }
            }
            Require(hardware.Calls == 0, "Selection validation touched hardware");
            Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            File.WriteAllText(Path.Combine(output, "verification.json"), JsonSerializer.Serialize(new { Status = "passed", Modules = 3,
                ChartToggle = true, CheckboxToggle = true, PreviewOnly = true, DragDoesNotSelect = true, ScrollPreserved = true, LegendsOutsidePlot = true,
                HardwareCalls = hardware.Calls, BindingErrors = errors.Messages, Images = images }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Unified modal selection UI passed: " + output);
        }
        finally { window.Close(); vm.DisposeSignals(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
    }
}
