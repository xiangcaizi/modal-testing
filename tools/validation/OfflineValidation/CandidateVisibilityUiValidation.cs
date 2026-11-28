using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

internal static partial class Program
{
    private static async Task ValidateCandidateVisibility(MainWindowViewModel vm, Window window, bool shared, string output, List<string> images)
    {
        var root = (FrameworkElement)window.Content;
        FrameworkElement view = shared ? Descendants(root).OfType<AdvancedSharedPanel>().Single() : Descendants(root).OfType<ModalAnalysisView>().Single();
        if (shared) { vm.SelectedTab = 7; vm.CommonWorkflowStep = 1; }
        else { vm.SelectedTab = 2; ((Expander)view.FindName("CandidateListPanel")).IsExpanded = true; }
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        var rows = shared ? vm.SharedAdvancedRows : vm.AdvancedRows;
        var selectedKeys = rows.Where(r => r.Included).Select(r => r.Pole.Key).ToHashSet();
        var checkedRow = rows.First();
        string State(AdvancedPoleRow r) => shared ? r.CombinedState : r.SingleState;
        var filter = new[] { "满足推荐", "待复核", "不推荐" }.First(f => f != State(checkedRow));
        var focus = rows.Last(r => r != checkedRow && State(r) != filter);
        var filterBox = Descendants(view).OfType<ComboBox>().Single(c => c.GetBindingExpression(ComboBox.SelectedItemProperty)?.ParentBinding.Path.Path ==
            (shared ? nameof(vm.SharedCandidateFilter) : nameof(vm.SingleCandidateFilter)));
        var allOrders = Descendants(view).OfType<CheckBox>().Single(c => c.GetBindingExpression(CheckBox.IsCheckedProperty)?.ParentBinding.Path.Path ==
            (shared ? nameof(vm.SharedCandidateAllOrders) : nameof(vm.SingleCandidateAllOrders)));
        var grid = (DataGrid)view.FindName(shared ? "Candidates" : "AdvancedPoles");
        filterBox.SelectedItem = "全部"; allOrders.IsChecked = true;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        checkedRow.Included = true; grid.SelectedItem = focus; focus.Included = false;
        filterBox.SelectedItem = filter;
        foreach (var expanded in new[] { false, true })
        {
            allOrders.IsChecked = expanded; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Require(grid.SelectedItem is AdvancedPoleRow r && r.Pole.Key == focus.Pole.Key, "Candidate filter changed the visible focus");
            Require(grid.Items.Contains(checkedRow) && grid.Items.Contains(focus), "Filter hid checked or focused candidates");
        }
        if (shared)
        {
            ((Expander)view.FindName("CandidateCriteria")).IsExpanded = true;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var summary = Descendants(view).OfType<TextBlock>().Single(t => t.GetBindingExpression(TextBlock.TextProperty)?.ParentBinding.Path.Path == nameof(vm.SharedConsistencyOverview));
            var noise = Descendants(view).OfType<CheckBox>().Single(c => c.GetBindingExpression(CheckBox.IsCheckedProperty)?.ParentBinding.Path.Path == nameof(vm.SharedCandidateNoiseConfirmed));
            var original = noise.IsChecked; noise.IsChecked = !original;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Require(summary.Text.Contains("待重新评估"), "Noise-policy checkbox left displayed assessment status stale");
            summary.BringIntoView(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var pendingShot = Path.Combine(output, "shared-pending-policy.png");
            await RenderVersionWindow(window, pendingShot, 960, 700); images.Add(pendingShot);
            noise.IsChecked = original;
            foreach (var (property, text) in new[] { (nameof(vm.SharedMinimumMac), "0.8"), (nameof(vm.SharedMaximumOrderError), "20") })
            {
                var input = Descendants(view).OfType<TextBox>().Single(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == property);
                var prior = input.Text; input.Text = text; input.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Require(summary.Text.Contains("待重新评估"), "Numeric criterion did not update displayed pending status");
                input.Text = prior; input.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
            }
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); Require(!summary.Text.Contains("待重新评估"), "Restored criteria remained pending");
            noise.IsChecked = !original; await vm.AssessSharedConsistencyAsync(); Require(!vm.HasError, vm.ErrorMessage);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Require(!summary.Text.Contains("待重新评估"), "Applied policy still displayed pending");
            Require(grid.SelectedItem is AdvancedPoleRow r && r.Pole.Key == focus.Pole.Key && grid.Items.Contains(r), "Reassessment lost filtered candidate focus");
        }
        grid.ScrollIntoView(grid.SelectedItem); grid.BringIntoView();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var screenshot = Path.Combine(output, shared ? "shared-filter-keeps-selection.png" : "single-filter-keeps-selection.png");
        await RenderVersionWindow(window, screenshot, 960, 700); images.Add(screenshot);
        foreach (var row in shared ? vm.SharedAdvancedRows : vm.AdvancedRows) row.Included = selectedKeys.Contains(row.Pole.Key);
        filterBox.SelectedItem = "全部"; allOrders.IsChecked = false;
    }
}
