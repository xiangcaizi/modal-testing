using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateCommonMethodNavigation(MainWindowViewModel vm, MainWindow window, string output, List<string> images)
    {
        var shared = ModalFocusFixture.Common(false); var matrix = ModalFocusFixture.Common(true);
        var path = Path.Combine(output, "method-navigation.mtproj");
        await new ProjectStore().SaveFileAsync(path, new(shared.Measurements.Concat(matrix.Measurements), shared.Measurements[0].Definition.Id,
            advancedSharedModal: shared.AdvancedSharedModal, polyreference: matrix.Polyreference));
        Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); vm.SelectedTab = 7; vm.CommonWorkflowStep = 0;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        var view = Descendants(window).OfType<SharedModalView>().Single();
        var method = (ComboBox)view.FindName("MethodSelector");
        var low = Descendants(view).OfType<TextBox>().Single(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == "SharedMinimum");
        var inputTable = (DataGrid)view.FindName("PointSelection");
        method.SelectedItem = vm.CommonMethods[1];
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(!vm.CommonScanPending && vm.SharedReferenceConfirmed, "Shared saved input was not restored");
        var sharedResult = vm.AdvancedSharedModal;
        low.Text = "45"; low.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        var deselected = vm.SharedSelections.First(s => s.IsSelected); inputTable.ScrollIntoView(deselected); inputTable.UpdateLayout();
        var check = Descendants(inputTable).OfType<CheckBox>().Single(c => ReferenceEquals(c.DataContext, deselected));
        check.IsChecked = false;
        var sharedIds = vm.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).Order().ToArray();
        vm.SharedSearch.Rows[0].MaximumHz = "unfinished";
        method.SelectedItem = vm.CommonMethods[2]; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(!vm.CommonScanPending && vm.MatrixConditionsConfirmed, "Matrix saved inputs inherited the shared draft");
        var matrixIds = matrix.Polyreference!.Scan.Input.Measurements.Select(m => m.Definition.Id).Order();
        Require(matrixIds.SequenceEqual(vm.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).Order()), "Matrix checkboxes show other inputs");
        var shot = Path.Combine(output, "method-navigation-matrix.png");
        await RenderVersionWindow(window, shot, 1200, 820); images.Add(shot);
        method.SelectedItem = vm.CommonMethods[1]; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(low.Text == "45" && sharedIds.SequenceEqual(vm.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).Order()), "Visible shared draft was lost");
        Require(vm.SharedSearch.Rows[0].MaximumHz == "unfinished" && ReferenceEquals(sharedResult, vm.AdvancedSharedModal), "Switching changed the refinement draft or computed result");
        Require(vm.CommonScanPending && !vm.SharedReferenceConfirmed, "Unfinished input should remain pending and unconfirmed");
        shot = Path.Combine(output, "method-navigation-shared-draft.png");
        await RenderVersionWindow(window, shot, 960, 700); images.Add(shot);
        Require(await vm.SaveProjectAsync(path), vm.ErrorMessage);
        Require(low.Text == "45", "Saving erased the unfinished editor");
        Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); vm.SelectedTab = 7; vm.CommonWorkflowStep = 0;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(!vm.CommonScanPending && low.Text == "40", "Reopening failed to restore applied inputs");
        method.SelectedItem = vm.CommonMethods[2]; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(!vm.CommonScanPending, "Reopening retained another method's input draft");
        var content = (ScrollViewer)view.FindName("CommonContent");
        foreach (var step in new[] { 1, 2 })
        {
            vm.CommonWorkflowStep = step;
            method.SelectedItem = vm.CommonMethods[1];
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            foreach (var target in new[] { 2, 1 })
            {
                content.ScrollToBottom();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
                Require(content.VerticalOffset > 50, "Method navigation fixture must start scrolled down");
                method.SelectedItem = vm.CommonMethods[target];
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
                Require(content.VerticalOffset < 1, "Changing method carried over the previous method's scroll position");
                Require(vm.CommonWorkflowStep == step, "Changing method unexpectedly changed the workflow step");
            }
        }
        method.SelectedItem = vm.CommonMethods[2];
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var linked = new ModalComparisonWindow(new CommonComparisonModel(vm)) { Owner = window };
        PrepareOffscreen(linked); linked.Show();
        try
        {
            var choice = Descendants(linked).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "联动窗口当前结果");
            method.SelectedItem = vm.CommonMethods[0]; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Require(choice.Items.Count == 0 && choice.SelectedIndex == -1 && linked.Model.Cards.Count == 0, "Uncomputed method shows an old result");
            shot = Path.Combine(output, "method-navigation-empty-viewer.png");
            await RenderVersionWindow(linked, shot, 760, 600); images.Add(shot);
            Require(await vm.SaveProjectAsync(path) && await vm.OpenProjectAsync(path), vm.ErrorMessage);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Require(vm.CommonMethod.Id == 0 && method.SelectedIndex == 0 && linked.Model.Cards.Count == 0, "Reopening replaced the selected uncomputed common method");
            method.SelectedItem = vm.CommonMethods[2]; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Require(choice.SelectedIndex >= 0 && linked.Model.Cards.Count == matrix.Measurements.Count, "Returning failed to restore the current result");
        }
        finally { linked.Close(); }
    }
}
