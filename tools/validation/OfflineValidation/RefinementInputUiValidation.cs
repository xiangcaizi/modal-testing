using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;

internal static partial class Program
{
    private static async Task ValidateRefinementInput(MainWindowViewModel vm, Window window, FrameworkElement panel, DataGrid table,
        bool common, bool realOrMatrix, string output, List<string> images)
    {
        var editor = common ? realOrMatrix ? vm.MatrixSearch : vm.SharedSearch : null;
        string Error() => editor?.Error ?? (realOrMatrix ? vm.RealModalSearchError : vm.ComplexSearchError);
        var command = common ? realOrMatrix ? vm.FitMatrixDynamicsCommand : vm.RefineSharedEqualCommand : realOrMatrix ? vm.FitRealModalCommand : vm.FitComplexModalCommand;
        var prefix = common ? realOrMatrix ? "matrix" : "shared" : realOrMatrix ? "real" : "complex";
        var saved = common ? (object?)vm.CommonCurrent : vm.AdvancedModal;
        window.Width = 760; window.Height = 600;
        table.ScrollIntoView(table.Items[0]); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        foreach (var (property, label) in new[] { ("MinimumHz", "频率下限"), ("MaximumHz", "频率上限"),
            ("MinimumDampingPercent", "阻尼下限"), ("MaximumDampingPercent", "阻尼上限") })
        {
            var box = Descendants(table).OfType<TextBox>().First(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == property);
            var original = box.Text;
            box.Text = "bad"; box.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            Require(!command.CanExecute(null) && Error().Contains("第 1 阶") && Error().Contains(label), "Refinement input did not identify its mode and field");
            var messageProperty = common ? "Error" : realOrMatrix ? "RealModalRunBlocker" : "ComplexRunBlocker";
            var message = Descendants(common ? panel : window).OfType<TextBlock>().Single(t =>
                t.GetBindingExpression(TextBlock.TextProperty)?.ParentBinding.Path.Path == messageProperty);
            Require(message.IsVisible && message.Text == Error(), "Visible refinement input error differs from validation");
            if (property == "MaximumDampingPercent")
            {
                message.BringIntoView(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var shot = Path.Combine(output, prefix + "-input-field-error.png"); await RenderVersionWindow(window, shot, 760, 600); images.Add(shot);
                Require(message.TranslatePoint(new Point(), window).Y >= 0 && message.TranslatePoint(new Point(0, message.ActualHeight), window).Y < window.ActualHeight - 24,
                    "Refinement input error clipped in compact window");
            }
            box.Text = original; box.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Require(Error().Length == 0 && command.CanExecute(null), "Correcting the input did not restore fitting");
        }
        Require(ReferenceEquals(saved, common ? (object?)vm.CommonCurrent : vm.AdvancedModal), "Editing refinement inputs replaced the result");
        var frequency = Descendants(table).OfType<TextBox>().First(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == "MinimumHz");
        Require((string)frequency.ToolTip == frequency.Text, "Full search bound is unavailable in tooltip");
    }
}
