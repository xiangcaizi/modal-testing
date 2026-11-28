using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateModalResultReset(MainWindowViewModel vm, Window window, bool common, bool matrix,
        string output, List<string> images)
    {
        var prefix = common ? matrix ? "matrix" : "shared" : "single";
        var path = Path.Combine(output, prefix + "-reset.mtproj");
        await new ProjectStore().SaveFileAsync(path, common ? ModalFocusFixture.Common(matrix) : ModalFocusFixture.Single());
        Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); vm.SelectedTab = common ? 7 : 2;
        if (common) vm.CommonWorkflowStep = 1;
        else
        {
            var view = Descendants(window).OfType<ModalAnalysisView>().Single();
            if (((FrameworkElement)view.FindName("SettingsCard")).Visibility != Visibility.Visible)
                ((Button)view.FindName("ToggleAnalysisSettings")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        var criteriaHeader = common ? matrix ? "稳定判据 · 重新扫描后应用" : "频率与阻尼判据（重新扫描后应用）" : "稳定比较容差";
        Descendants(window).OfType<Expander>().Single(e => e.IsVisible && Equals(e.Header, criteriaHeader)).IsExpanded = true;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        var property = common ? matrix ? nameof(vm.PolyFrequencyTolerance) : nameof(vm.SharedFrequencyTolerance) : nameof(vm.AdvancedFrequencyTolerance);
        var input = Descendants(window).OfType<TextBox>().Single(t => t.IsVisible && t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == property);
        input.Text = "2.5"; input.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        if (common) vm.SharedSelections.First(s => s.IsSelected).IsSelected = false;
        var ids = vm.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).Order().ToArray();
        var command = common ? matrix ? vm.ClearPolyCommand : vm.ClearSharedAdvancedCommand : vm.ClearAnalysisCommand;
        var button = Descendants(window).OfType<Button>().Single(b => b.IsVisible && ReferenceEquals(b.Command, command));
        Require(button.IsEnabled, "Clear result action unavailable");
        ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        Require(input.Text == "2.5", "Clear result replaced the visible scan draft");
        Require(common ? !vm.HasCommonCurrent : vm.AdvancedModal is null, "Clear action retained a computed result");
        Require(!button.IsEnabled, "Clear action still enabled after clearing");
        if (common) Require(ids.SequenceEqual(vm.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).Order()), "Clearing changed the input selection");
        input.BringIntoView(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var shot = Path.Combine(output, prefix + "-cleared-keeps-settings.png");
        await RenderVersionWindow(window, shot, 960, 700); images.Add(shot);
        Require(await vm.SaveProjectAsync(path), vm.ErrorMessage);
        Require(input.Text == "2.5", "Saving cleared the session draft");
        Require(await vm.OpenProjectAsync(path), vm.ErrorMessage);
        Require(common ? !vm.HasCommonCurrent : vm.AdvancedModal is null, "Reopening resurrected the cleared result");
    }
}
