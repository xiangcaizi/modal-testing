using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateCommonReadiness(MainWindowViewModel vm, Window window, string output, List<string> images)
    {
        foreach (var method in new[] { 0, 1, 2 })
        {
            var name = "readiness-" + method; var path = Path.Combine(output, name + ".mtproj");
            var items = SharedModalFixture.Create();
            var project = method == 0 ? new ModalProject(items, items[0].Definition.Id, sharedModal: SharedModalFixture.Exact(items, false)) : ModalFocusFixture.Common(method == 2);
            await new ProjectStore().SaveFileAsync(path, project); Require(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            vm.SelectedTab = 7; vm.CommonWorkflowStep = 0; window.Width = 760; window.Height = 600;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            var confirmation = Descendants(window).OfType<CheckBox>().Single(c => c.GetBindingExpression(CheckBox.IsCheckedProperty)?.ParentBinding.Path.Path ==
                (method == 2 ? nameof(vm.MatrixConditionsConfirmed) : nameof(vm.SharedReferenceConfirmed)));
            confirmation.IsChecked = false; confirmation.GetBindingExpression(CheckBox.IsCheckedProperty)!.UpdateSource();
            vm.CommonIdentifyCommand.Execute(null); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            var command = method == 0 ? vm.FitSharedCommand : method == 1 ? vm.ScanSharedAdvancedCommand : vm.ScanPolyCommand;
            var start = Descendants(window).OfType<Button>().Single(b => b.IsVisible && ReferenceEquals(b.Command, command));
            var field = method == 0 ? nameof(vm.SharedLocalInputError) : method == 1 ? nameof(vm.SharedInputError) : nameof(vm.PolyInputError);
            var error = Descendants(window).OfType<IdentificationInputFeedback>().Single(t => t.GetBindingExpression(IdentificationInputFeedback.MessageProperty)?.ParentBinding.Path.Path == field);
            var back = Descendants(window).OfType<Button>().Single(b => b.IsVisible && ReferenceEquals(b.Command, vm.CommonInputsCommand));
            Require(!start.IsEnabled && error.Message.Contains("确认") && back.IsEnabled, "Missing declaration has no visible recovery path");
            var shot = Path.Combine(output, name + "-unconfirmed.png"); await RenderVersionWindow(window, shot, 760, 600); images.Add(shot);
            Require(back.ActualHeight >= 30, "Recovery button lost the application control style");
            Require(error.TranslatePoint(new Point(0, error.ActualHeight), window).Y <= window.ActualHeight, "Declaration error outside compact window");
            ((IInvokeProvider)new ButtonAutomationPeer(back).GetPattern(PatternInterface.Invoke)!).Invoke();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Require(vm.ShowCommonInput && confirmation.IsChecked == false, "Return to input confirmed conditions or failed to navigate");
            confirmation.IsChecked = true; confirmation.GetBindingExpression(CheckBox.IsCheckedProperty)!.UpdateSource();
            vm.CommonIdentifyCommand.Execute(null); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Require(start.IsEnabled && error.Visibility == Visibility.Collapsed && !back.IsVisible, "Confirmation did not restore start and hide recovery");
            Require(!vm.IsDirty, "Declaration/navigation changed the calculated project");
            shot = Path.Combine(output, name + "-confirmed.png"); await RenderVersionWindow(window, shot, 960, 700); images.Add(shot);
        }

        var matrixItems = CmifFixture.Create(); var matrixPath = Path.Combine(output, "readiness-cmif.mtproj");
        await new ProjectStore().SaveFileAsync(matrixPath, new(matrixItems, matrixItems[0].Definition.Id));
        Require(await vm.OpenProjectAsync(matrixPath), vm.ErrorMessage); vm.SelectedTab = 7; vm.CommonWorkflowStep = 0;
        vm.SharedMinimum = "80"; vm.SharedMaximum = "120"; vm.MatrixConditionsConfirmed = true;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var section = Descendants(window).OfType<Expander>().Single(e => Equals(e.Header, "输入组织 · 响应 × 激励")); section.IsExpanded = true;
        var auxiliary = Descendants(window).OfType<Expander>().Single(e => Equals(e.Header, "CMIF 辅助观察")); auxiliary.IsExpanded = true;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var band = Descendants(window).OfType<TextBox>().Single(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == nameof(vm.SharedMinimum));
        band.Text = "bad"; band.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        var calculate = Descendants(window).OfType<Button>().Single(b => ReferenceEquals(b.Command, vm.CalculateCmifCommand));
        var message = Descendants(window).OfType<TextBlock>().Single(t => t.GetBindingExpression(TextBlock.TextProperty)?.ParentBinding.Path.Path == nameof(vm.CmifInputError));
        Require(!calculate.IsEnabled && message.Text.Contains("起始频率"), "CMIF bad input lacks a field error");
        window.Width = 760; window.Height = 600; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); calculate.BringIntoView();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var imagePath = Path.Combine(output, "readiness-cmif-invalid.png"); await RenderVersionWindow(window, imagePath, 760, 600); images.Add(imagePath);
        Require(message.TranslatePoint(new Point(0, 0), window).Y >= 0 && message.TranslatePoint(new Point(0, message.ActualHeight), window).Y <= window.ActualHeight,
            "CMIF field error is outside the compact viewport");
        band.Text = "80"; band.GetBindingExpression(TextBox.TextProperty)!.UpdateSource(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(calculate.IsEnabled && message.Visibility == Visibility.Collapsed, "CMIF correction did not restore calculation");
        imagePath = Path.Combine(output, "readiness-cmif-corrected.png"); await RenderVersionWindow(window, imagePath, 960, 700); images.Add(imagePath);
    }
}
