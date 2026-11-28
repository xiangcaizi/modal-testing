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
    private static async Task ValidateRefinementRecovery(MainWindowViewModel vm, Window window, FrameworkElement settingsPanel,
        DataGrid table, bool common, bool realOrMatrix, string expectedText, string output, List<string> images)
    {
        var root = (FrameworkElement)window.Content;
        var editor = common ? realOrMatrix ? vm.MatrixSearch : vm.SharedSearch : null;
        var command = editor?.RestoreAppliedCommand ?? (realOrMatrix ? vm.RestoreRealSettingsCommand : vm.RestoreComplexSettingsCommand);
        bool Pending() => editor?.SettingsPending ?? (realOrMatrix ? vm.RealModalSettingsPending : vm.ComplexSettingsPending);
        Require(Pending(), "Edited refinement settings were not marked pending");
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        var recover = Descendants(settingsPanel).OfType<Button>().Single(b => ReferenceEquals(b.Command, command));
        Require(recover.IsVisible && recover.IsEnabled, "Refinement recovery button unavailable");
        if (editor is not null)
            Require(Descendants(settingsPanel).OfType<TextBlock>().Any(t => t.IsVisible && t.Text == editor.PendingNotice && t.Text.Contains("待计算")),
                "Common pending settings notice missing");
        var savedResult = common ? (object?)vm.CommonCurrent : vm.AdvancedModal;
        var exportKind = vm.SelectedExportContentKind;
        var prefix = common ? realOrMatrix ? "matrix" : "shared" : realOrMatrix ? "real" : "complex";
        var scroll = common ? (ScrollViewer)Descendants(root).OfType<SharedModalView>().Single().FindName("CommonContent")
            : (ScrollViewer)Descendants(root).OfType<ModalAnalysisView>().Single().FindName("ResultsScroll");
        await ShowAtTop(settingsPanel, 760, 600);
        var buttonTop = recover.TransformToAncestor(scroll).Transform(new Point()).Y;
        Require(buttonTop >= 0 && buttonTop + recover.ActualHeight <= scroll.ActualHeight, "Recovery button clipped at small window size");
        var shot = Path.Combine(output, prefix + "-pending-refinement.png");
        await RenderVersionWindow(window, shot, 760, 600); images.Add(shot);
        ((IInvokeProvider)new ButtonAutomationPeer(recover).GetPattern(PatternInterface.Invoke)).Invoke();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        Require(!Pending() && !recover.IsVisible, "Recovery did not clear refinement pending status");
        Require(ReferenceEquals(savedResult, common ? (object?)vm.CommonCurrent : vm.AdvancedModal) && vm.SelectedExportContentKind == exportKind,
            "Refinement recovery replaced the computed result or export choice");
        table.ScrollIntoView(table.Items[0]); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        Require(Descendants(table).OfType<TextBox>().First(t => t.IsVisible).Text == expectedText, "Restored bounds did not update on screen");
        await ShowAtTop(settingsPanel, 960, 700);
        shot = Path.Combine(output, prefix + "-recovered-refinement.png");
        await RenderVersionWindow(window, shot, 960, 700); images.Add(shot);

        async Task ShowAtTop(FrameworkElement target, int width, int height)
        {
            window.Width = width; window.Height = height;
            root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            scroll.ScrollToVerticalOffset(scroll.VerticalOffset + target.TransformToAncestor(scroll).Transform(new Point()).Y);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        }
    }
}
