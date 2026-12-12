using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateModalScanInput(MainWindowViewModel vm, Window window, bool common, bool matrix,
        string output, List<string> images)
    {
        var prefix = common ? matrix ? "matrix" : "shared" : "single";
        var path = Path.Combine(output, prefix + "-scan-input.mtproj");
        await new ProjectStore().SaveFileAsync(path, common ? ModalFocusFixture.Common(matrix) : ModalFocusFixture.Single());
        Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); vm.SelectedTab = common ? 7 : 2;
        if (common) vm.CommonWorkflowStep = 1;
        else
        {
            var view = Descendants(window).OfType<ModalAnalysisView>().Single();
            if (((FrameworkElement)view.FindName("SettingsCard")).Visibility != Visibility.Visible)
                ((Button)view.FindName("ToggleAnalysisSettings")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        window.Width = 760; window.Height = 600;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        var property = common ? matrix ? nameof(vm.PolyHighDegree) : nameof(vm.SharedHighOrder) : nameof(vm.AdvancedHighOrder);
        var input = Descendants(window).OfType<TextBox>().Single(t => t.IsVisible && t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == property);
        var original = input.Text;
        var command = common ? matrix ? vm.ScanPolyCommand : vm.ScanSharedAdvancedCommand : vm.RunAnalysisCommand;
        var button = Descendants(window).OfType<Button>().Single(b => b.IsVisible && ReferenceEquals(b.Command, command));
        var errorProperty = common ? matrix ? nameof(vm.PolyInputError) : nameof(vm.SharedInputError) : nameof(vm.AnalysisInputFeedback);
        var error = Descendants(window).OfType<IdentificationInputFeedback>().Single(t => t.GetBindingExpression(IdentificationInputFeedback.MessageProperty)?.ParentBinding.Path.Path == errorProperty);
        input.BringIntoView(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(button.IsEnabled, "Valid scan input disabled the start button");
        input.Text = "bad"; input.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(!button.IsEnabled && error.IsVisible && error.Message.Contains(matrix ? "最高次数" : "最高模型阶次"), "Invalid scan text was not explained before submission");
        var shot = Path.Combine(output, prefix + "-scan-input-invalid.png");
        await RenderVersionWindow(window, shot, 760, 600); images.Add(shot);
        Require(error.IsVisible && error.TranslatePoint(new Point(0, 0), window).Y >= 0 &&
            error.TranslatePoint(new Point(0, error.ActualHeight), window).Y <= window.ActualHeight,
            "Scan error is outside the compact viewport");
        input.Text = original; input.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(button.IsEnabled && error.Message.Length == 0, "Correcting input did not restore start or clear the error");
        Require(error.Visibility == Visibility.Collapsed, "Valid scan retains an empty warning area");
        Require(!vm.IsDirty, "Editing scan input modified the calculated project");
        shot = Path.Combine(output, prefix + "-scan-input-corrected.png");
        await RenderVersionWindow(window, shot, 960, 700); images.Add(shot);
    }
}
