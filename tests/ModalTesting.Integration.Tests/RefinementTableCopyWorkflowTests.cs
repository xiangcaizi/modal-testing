using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public Task RefinementTablesCopyFullPrecisionWithConsistentCellSelection(bool common) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        UserControl view = common ? new AdvancedSharedPanel() : new ModalAnalysisView();
        var window = new Window { DataContext = vm, Content = view, Width = 1050, Height = 800, Left = -10000, Top = -10000,
            ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None };
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), common ? ModalFocusFixture.Common(false) : ModalFocusFixture.Single());
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            if (common) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            else await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            Assert.False(vm.HasError, vm.ErrorMessage);
            window.Show(); vm.CommonWorkflowStep = 2;
            if (common) ((Expander)view.FindName("RefinementPanel")).IsExpanded = true;
            else
            {
                ((TabItem)view.FindName("SingleRefinementPanel")).IsSelected = true;
                ((Expander)view.FindName("ComplexReviewDetails")).IsExpanded = true;
            }
            await Idle();
            var grid = Children(view).OfType<DataGrid>().Single(g => g.Items.Count > 0 && g.Items[0] is SharedRefinementRow);
            var row = (SharedRefinementRow)grid.Items[0];
            Assert.Equal(row.AfterHz.ToString("R", CultureInfo.InvariantCulture), grid.Columns[1].OnCopyingCellClipboardContent(row)?.ToString());
            Assert.Equal(DataGridSelectionUnit.Cell, grid.SelectionUnit);
            Assert.Equal(new[] { "原频率 Hz", "精修频率 Hz", "原阻尼 %", "精修阻尼 %" }, grid.Columns.Select(c => c.Header?.ToString()));
            grid.SelectedCells.Add(new(row, grid.Columns[0])); grid.SelectedCells.Add(new(row, grid.Columns[1]));
            Assert.True(ApplicationCommands.Copy.CanExecute(null, grid));
            var text = ResultTableCopy.SelectedText(grid);
            Assert.Contains(row.AfterHz.ToString("R", CultureInfo.InvariantCulture), text);
            grid.BringIntoView(); await Idle();
            var header = Children(grid).OfType<DataGridColumnHeader>().Single(h => h.Column == grid.Columns[1]);
            typeof(DataGridColumnHeader).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(header, null);
            await Idle();
            typeof(DataGridColumnHeader).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(header, null);
            await Idle();
            Assert.Equal(text, ResultTableCopy.SelectedText(grid));
            if (common)
            {
                var errors = Children(view).OfType<DataGrid>().Single(g => g.Items.Count > 0 && g.Items[0] is SharedRefinementErrorRow);
                var error = (SharedRefinementErrorRow)errors.Items[0];
                Assert.Equal(DataGridSelectionUnit.Cell, errors.SelectionUnit);
                Assert.Equal(error.AfterPercent.ToString("R", CultureInfo.InvariantCulture), errors.Columns[2].OnCopyingCellClipboardContent(error)?.ToString());
                errors.SelectedCells.Add(new(error, errors.Columns[2]));
                Assert.Contains(error.AfterPercent.ToString("R", CultureInfo.InvariantCulture), ResultTableCopy.SelectedText(errors));
            }
            (common ? vm.ClearSharedRefinementCommand : vm.ClearSingleRefinementCommand).Execute(null);
            await Idle(); Assert.Empty(grid.Items.Cast<object>()); Assert.Empty(grid.SelectedCells);
            Assert.False(ApplicationCommands.Copy.CanExecute(null, grid));
        }
        finally { window.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        static IEnumerable<DependencyObject> Children(DependencyObject parent)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var descendant in Children(child)) yield return descendant; }
        }
    });
}
