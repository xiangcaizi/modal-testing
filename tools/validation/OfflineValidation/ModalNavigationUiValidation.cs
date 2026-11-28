using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

internal static partial class Program
{
    private static async Task ValidateSingleNavigation(MainWindowViewModel vm, MainWindow window, ModalAnalysisView view,
        string path, string output, List<string> images)
    {
        Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); vm.SelectedTab = 2;
        if (((FrameworkElement)view.FindName("SettingsCard")).Visibility != Visibility.Visible)
            ((Button)view.FindName("ToggleAnalysisSettings")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var first = vm.CurrentMeasurement!.Id; var result = vm.AdvancedModal!;
        var algorithm = (ComboBox)view.FindName("IdentificationSelector");
        var highOrder = Descendants(view).OfType<TextBox>().Single(t => AutomationProperties.GetName(t) == "最大模型阶次");
        Require(highOrder.IsVisible && algorithm.IsVisible, "Scan controls are not visible for editing");
        algorithm.SelectedItem = vm.ModalIdentificationMethods.Single(m => m.Method == ModalIdentificationMethod.VectorFitting);
        highOrder.Text = "unfinished"; highOrder.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        var grid = (DataGrid)view.FindName("AdvancedPoles"); grid.SelectedItem = vm.AdvancedRows.Last();
        var candidate = vm.AdvancedCandidate!.Pole.Key;
        var include = Descendants(view).OfType<CheckBox>().Single(c => c.GetBindingExpression(CheckBox.IsCheckedProperty)?.ParentBinding.Path.Path == "AdvancedCandidate.Included");
        include.IsChecked = !include.IsChecked;
        var keys = vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToArray();
        Require(vm.SingleScanPending && vm.SingleSelectionPending, "Navigation edits were not applied through controls");
        Require(vm.AddMeasurement(), "Could not create isolated measurement"); vm.SelectedTab = 2;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(highOrder.Text == "24" && vm.AdvancedRows.Count == 0, "New measurement inherited another scan draft");
        var measurement = (ComboBox)window.FindName("MeasurementSelector");
        measurement.SelectedItem = vm.Measurements.Single(m => m.Id == first);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(highOrder.Text == "unfinished" && algorithm.SelectedItem is ModalIdentificationOption { Method: ModalIdentificationMethod.VectorFitting }, "Visible scan settings were lost");
        Require(grid.SelectedItem is AdvancedPoleRow row && row.Pole.Key == candidate, "Candidate focus was lost");
        Require(keys.SequenceEqual(vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key)), "Candidate checks were lost");
        Require(ReferenceEquals(result, vm.AdvancedModal), "Navigation changed the computed result");
        Require(measurement.SelectedIndex >= 0 && Descendants(measurement).OfType<TextBlock>().Any(t => t.IsVisible && t.Text == vm.SelectedMeasurement!.DisplayLabel), "Measurement label is blank");
        var shot = Path.Combine(output, "single-navigation-drafts.png");
        await RenderVersionWindow(window, shot, 1200, 820); images.Add(shot);
        var saved = Path.Combine(output, "navigation.mtproj");
        Require(await vm.SaveProjectAsync(saved), vm.ErrorMessage);
        Require(highOrder.Text == "unfinished", "Saving erased the session draft");
        Require(await vm.OpenProjectAsync(saved), vm.ErrorMessage); vm.SelectedTab = 2;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(!vm.SingleScanPending && !vm.SingleSelectionPending && vm.AdvancedModal!.CurrentResult == result.CurrentResult, "Reopening did not restore computed settings");
        Require(highOrder.Text == result.Options.MaximumOrder.ToString(), "Visible order did not restore");
        shot = Path.Combine(output, "single-navigation-reopened.png");
        await RenderVersionWindow(window, shot, 1200, 820); images.Add(shot);
    }
}
