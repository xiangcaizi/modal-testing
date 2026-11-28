using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

internal static partial class Program
{
    private static async Task ValidateModalScanDraft(MainWindowViewModel vm, Window window, bool common, bool matrix,
        string output, List<string> images)
    {
        var root = (FrameworkElement)window.Content;
        vm.SelectedTab = common ? 7 : 2;
        if (common) vm.CommonWorkflowStep = 1;
        else
        {
            var view = Descendants(root).OfType<ModalAnalysisView>().Single();
            if (((FrameworkElement)view.FindName("SettingsCard")).Visibility != Visibility.Visible)
                ((Button)view.FindName("ToggleAnalysisSettings")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        var property = common ? matrix ? nameof(vm.PolyHighDegree) : nameof(vm.SharedHighOrder) : nameof(vm.AdvancedHighOrder);
        var input = Descendants(root).OfType<TextBox>().Single(t => t.IsVisible && t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == property);
        var command = common ? matrix ? vm.ReconstructPolyCommand : vm.ReconstructSharedAdvancedCommand : vm.ReconstructAdvancedCommand;
        var button = Descendants(root).OfType<Button>().Single(b => b.IsVisible && ReferenceEquals(b.Command, command));
        var original = input.Text; var enabled = button.IsEnabled;
        input.Text = original + ".0"; input.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(!button.IsEnabled, "Modified scan settings left reconstruction button active");
        Require(common ? vm.CommonScanPending : vm.SingleScanPending, "Invalid order draft was not marked pending");
        var statusProperty = common ? nameof(vm.CommonSelectionNotice) : nameof(vm.SingleWorkflowStatus);
        var status = Descendants(root).OfType<TextBlock>().First(t => t.IsVisible && t.GetBindingExpression(TextBlock.TextProperty)?.ParentBinding.Path.Path == statusProperty);
        Require(status.Text.Contains("扫描"), "Pending scan status not shown alongside disabled reconstruction");
        status.BringIntoView(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var prefix = common ? matrix ? "matrix" : "shared" : "single";
        var shot = Path.Combine(output, prefix + "-pending-scan.png");
        await RenderVersionWindow(window, shot, 960, 700); images.Add(shot);
        if (common)
        {
            vm.CommonWorkflowStep = 2; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var notice = Descendants(root).OfType<TextBlock>().Single(t => t.IsVisible && t.GetBindingExpression(TextBlock.TextProperty)?.ParentBinding.Path.Path == nameof(vm.CommonSelectionNotice));
            Require(notice.Text.Contains("扫描阶次") && notice.Text.Contains("上次结果"), "Result page concealed pending scan input");
            notice.BringIntoView(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            shot = Path.Combine(output, prefix + "-pending-scan-results.png");
            await RenderVersionWindow(window, shot, 760, 600); images.Add(shot);
            vm.CommonWorkflowStep = 1; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
        var recoveryCommand = common ? vm.RestoreCommonScanSettingsCommand : vm.RestoreSingleScanSettingsCommand;
        var recover = Descendants(root).OfType<Button>().Single(b => b.IsVisible && ReferenceEquals(b.Command, recoveryCommand));
        Require(recover.IsEnabled && recover.Content?.ToString() == "恢复扫描设置", "Scan recovery action unavailable");
        var savedResult = common ? (object?)vm.CommonCurrent : vm.AdvancedModal;
        if (common)
        {
            var workflow = Descendants(root).OfType<SharedModalView>().Single();
            var scroll = (ScrollViewer)workflow.FindName("CommonContent");
            scroll.ScrollToBottom(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Require(scroll.VerticalOffset > 0, "Workflow scroll test did not leave the top");
            vm.CommonWorkflowStep = 0; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Require(scroll.VerticalOffset < 1, "New workflow step retained the previous step's scroll offset");
            Require(recover.IsVisible && status.IsVisible, "Input page hides scan recovery status");
            shot = Path.Combine(output, prefix + "-recover-from-input.png");
            await RenderVersionWindow(window, shot, 760, 600); images.Add(shot);
        }
        ((IInvokeProvider)new ButtonAutomationPeer(recover).GetPattern(PatternInterface.Invoke)).Invoke();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(!(common ? vm.CommonScanPending : vm.SingleScanPending) && !recover.IsVisible, "Recovery did not clear the visible pending action");
        Require(ReferenceEquals(savedResult, common ? (object?)vm.CommonCurrent : vm.AdvancedModal), "Recovery replaced the computed result");
        if (common) { vm.CommonWorkflowStep = 1; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); }
        Require(button.IsEnabled == enabled && input.Text == original, "Recovery left button state or input text stale");
        shot = Path.Combine(output, prefix + "-recovered-scan.png");
        await RenderVersionWindow(window, shot, 960, 700); images.Add(shot);
        if (!common)
        {
            var band = Descendants(root).OfType<TextBox>().Single(t => t.IsVisible && t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == nameof(vm.AnalysisMaximum));
            var prior = band.Text; band.Text = ""; band.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Require(!button.IsEnabled && status.Text.Contains("扫描"), "Frequency-band edit left button or workflow status stale");
            shot = Path.Combine(output, "single-pending-band.png");
            await RenderVersionWindow(window, shot, 960, 700); images.Add(shot);
            band.Text = prior; band.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Require(!vm.SingleScanPending && button.IsEnabled == enabled, "Restoring frequency band left reconstruction disabled");
        }
    }
}
