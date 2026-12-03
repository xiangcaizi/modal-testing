using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateBoundFields(MainWindowViewModel vm, MainWindow window, int path, string output, List<string> images)
    {
        foreach (var real in path == 2 ? new[] { true } : new[] { false, true })
        {
            var prefix = $"bound-field-{path}-{(real ? "real" : "complex")}";
            var input = Path.Combine(output, prefix + ".mtproj");
            await new ProjectStore().SaveFileAsync(input, path == 0 ? ModalFocusFixture.Single() : ModalFocusFixture.Common(path == 2));
            Require(await vm.OpenProjectAsync(input), vm.ErrorMessage);
            if (path == 0 && !real) await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 0) await vm.FitRealModalAsync();
            else if (path == 2) await vm.FitMatrixDynamicsAsync();
            else if (real) await vm.RefineSharedRealAsync();
            else await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            Require(!vm.HasError, vm.ErrorMessage);
            Require(path == 0 ? vm.PrepareCurrentDynamicsExport() : vm.PrepareCommonExport(), "Cannot export baseline");
            var before = Path.Combine(output, prefix + "-before.csv");
            Require(await vm.ExportResultsAsync(before), vm.ErrorMessage);
            vm.SelectedTab = path == 0 ? 2 : 7; vm.CommonWorkflowStep = 2; await Idle();
            FrameworkElement panel;
            if (path == 0)
            {
                var single = Descendants(window).OfType<ModalAnalysisView>().Single();
                ((TabItem)single.FindName(real ? "RealDynamicsPanel" : "SingleRefinementPanel")).IsSelected = true; await Idle();
                panel = real ? Descendants(single).OfType<RealModalPanel>().Single() : Descendants(single).OfType<ComplexModalSettingsPanel>().Single();
            }
            else if (path == 2) { vm.MatrixDynamicsExpanded = true; await Idle(); panel = Descendants(window).OfType<MatrixDynamicsPanel>().Single(); }
            else
            {
                var shared = Descendants(window).OfType<AdvancedSharedPanel>().Single();
                var section = (Expander)shared.FindName(real ? "RealRefinementPanel" : "RefinementPanel"); section.IsExpanded = true; panel = section;
            }
            await Idle();
            var editor = Descendants(panel).OfType<ModalBoundsEditor>().Single();
            var grid = (DataGrid)editor.FindName("BoundsTable");
            var row = editor.Rows![1];
            grid.ScrollIntoView(row); await Idle();
            var text = Descendants(grid).OfType<TextBox>().Single(t => ReferenceEquals(t.DataContext, row) && BindingOperations.GetBinding(t, TextBox.TextProperty)?.Path.Path == nameof(RealModalBoundRow.MaximumDampingPercent));
            var original = row.MaximumDampingPercent;
            text.SetCurrentValue(TextBox.TextProperty, "100"); text.GetBindingExpression(TextBox.TextProperty)!.UpdateSource(); await Idle();
            Require(Validation.GetHasError(text) && Validation.GetErrors(text)[0].ErrorContent.ToString()!.Contains("第 2 阶"), "Bound error not located at the correct mode/field");
            Require(AutomationProperties.GetName(text).Contains("模态 2") && AutomationProperties.GetHelpText(text).Contains("100%"), "Bound field lacks accessible identity/error");
            if (path == 1 && real)
                Require(Descendants(panel).OfType<TextBlock>().Count(t => t.IsVisible && t.Text == vm.SharedRealSearch.Error) == 1, "The same bound error is displayed twice");
            foreach (var width in new[] { 1200, 760 })
            {
                window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle(); editor.BringIntoView(); await Idle();
                var scroll = Descendants(grid).OfType<ScrollViewer>().First();
                var first = Descendants(grid).OfType<DataGridCell>().First(c => c.Column == grid.Columns[0]);
                var x = first.TransformToAncestor(grid).Transform(new Point()).X;
                scroll.ScrollToRightEnd(); await Idle();
                Require(Math.Abs(first.TransformToAncestor(grid).Transform(new Point()).X - x) < 1, "Mode identity scrolled away");
                var shot = Path.Combine(output, prefix + $"-{width}.png"); await RenderVersionWindow(window, shot, width, (int)window.Height); images.Add(shot);
                var cellRect = first.TransformToAncestor(window).TransformBounds(new Rect(first.RenderSize));
                var tableRect = grid.TransformToAncestor(window).TransformBounds(new Rect(grid.RenderSize));
                await File.WriteAllTextAsync(Path.Combine(output, prefix + $"-{width}-layout.txt"),
                    $"Cell={cellRect}; Table={tableRect}; Frozen={grid.Columns[0].IsFrozen}; Offset={scroll.HorizontalOffset}; Extent={scroll.ExtentWidth}; Viewport={scroll.ViewportWidth}");
                Require(cellRect.Left >= tableRect.Left - 1 && cellRect.Right <= tableRect.Right + 1, "Frozen mode column is outside the visible table");
                Require(cellRect.Width >= 56, "Mode number column shrank until its content was clipped");
            }
            Require(path == 0 ? vm.PrepareCurrentDynamicsExport() : vm.PrepareCommonExport(), "Cannot export with pending invalid draft");
            var after = Path.Combine(output, prefix + "-draft.csv"); Require(await vm.ExportResultsAsync(after), vm.ErrorMessage);
            Require(await File.ReadAllTextAsync(before) == await File.ReadAllTextAsync(after), "Invalid display draft changed saved result export");
            text.SetCurrentValue(TextBox.TextProperty, original); text.GetBindingExpression(TextBox.TextProperty)!.UpdateSource(); await Idle();
            Require(!Validation.GetHasError(text) && !row.HasErrors, "Corrected field retained old error");
            Require(await vm.SaveProjectAsync(input) && await vm.OpenProjectAsync(input), vm.ErrorMessage);
            var rows = path == 0 ? real ? vm.RealModalBoundRows : vm.ComplexBoundRows : path == 2 ? vm.MatrixSearch.Rows : real ? vm.SharedRealSearch.Rows : vm.SharedSearch.Rows;
            Require(rows.All(r => !r.HasErrors), "Reopened valid settings show errors");
        }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    }
}
