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
    private static async Task ValidateModalSelection(MainWindowViewModel vm, Window window, bool common, bool matrix, string output, List<string> images)
    {
        var prefix = common ? matrix ? "matrix" : "shared" : "single";
        var path = Path.Combine(output, prefix + "-selection.mtproj");
        await new ProjectStore().SaveFileAsync(path, matrix ? ModalSelectionFixture.Matrix() : ModalSelectionFixture.SingleOrShared(common, "near"));
        Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); vm.SelectedTab = common ? 7 : 2;
        if (common) vm.CommonWorkflowStep = 1;
        vm.SharedCandidateFilter = vm.SingleCandidateFilter = "全部"; vm.SharedCandidateAllOrders = vm.SingleCandidateAllOrders = true;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        FrameworkElement view = matrix ? Descendants(window).OfType<PolyreferencePanel>().Single() : common
            ? Descendants(window).OfType<AdvancedSharedPanel>().Single() : Descendants(window).OfType<ModalAnalysisView>().Single();
        if (!common) ((Expander)view.FindName("CandidateListPanel")).IsExpanded = true;
        var grid = (DataGrid)view.FindName(common ? "Candidates" : "AdvancedPoles");
        var command = matrix ? vm.ReconstructPolyCommand : common ? vm.ReconstructSharedAdvancedCommand : vm.ReconstructAdvancedCommand;
        var button = Descendants(window).OfType<Button>().Single(b => ReferenceEquals(b.Command, command));
        object conflicting;
        if (matrix)
        {
            var keys = ModalSelectionFixture.MatrixConflictKeys(vm.Polyreference!.Scan, true);
            foreach (var row in vm.PolyCandidates) row.Included = false;
            await Check(vm.PolyCandidates.Single(r => r.Pole.Key == keys[0]), true);
            conflicting = vm.PolyCandidates.Single(r => r.Pole.Key == keys[1]);
        }
        else conflicting = (common ? vm.SharedAdvancedRows : vm.AdvancedRows)[1];
        await Check(conflicting, true);
        var property = matrix ? nameof(vm.PolyReconstructionError) : common ? nameof(vm.SharedReconstructionError) : nameof(vm.SingleWorkflowStatus);
        var message = Descendants(window).OfType<TextBlock>().Single(t => t.GetBindingExpression(TextBlock.TextProperty)?.ParentBinding.Path.Path == property);
        Require(!button.IsEnabled && message.Text.Contains(matrix ? "重复组" : "近乎重复"), "Selection conflict did not disable reconstruction and explain the conflicting poles");
        window.Width = 760; window.Height = 600; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        message.BringIntoView(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var shot = Path.Combine(output, prefix + "-selection-invalid.png"); await RenderVersionWindow(window, shot, 760, 600); images.Add(shot);
        Require(message.TranslatePoint(new Point(0, 0), window).Y >= 0 && message.TranslatePoint(new Point(0, message.ActualHeight), window).Y <= window.ActualHeight,
            "Selection conflict outside compact window");
        await Check(conflicting, false);
        Require(button.IsEnabled, "Removing a conflicting candidate did not restore reconstruction");
        if (common) Require(message.Visibility == Visibility.Collapsed, "Correcting selection retained an empty warning");
        else Require(!message.Text.Contains("近乎重复"), "Single workflow retained the old conflict");
        Require(!vm.IsDirty, "Candidate editing replaced the committed result");
        window.Width = 960; window.Height = 700; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        button.BringIntoView(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        shot = Path.Combine(output, prefix + "-selection-corrected.png"); await RenderVersionWindow(window, shot, 960, 700); images.Add(shot);
        Require(button.IsVisible && button.TranslatePoint(new Point(0, 0), window).Y >= 240 &&
            button.TranslatePoint(new Point(0, button.ActualHeight), window).Y < window.ActualHeight - 30,
            "Corrected reconstruction action outside the visible work area");

        async Task Check(object row, bool included)
        {
            grid.ScrollIntoView(row, grid.Columns[0]); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); grid.UpdateLayout();
            var content = grid.Columns[0].GetCellContent(row);
            var check = content as CheckBox ?? Descendants(content).OfType<CheckBox>().Single();
            check.IsChecked = included; check.GetBindingExpression(CheckBox.IsCheckedProperty)!.UpdateSource();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        }
    }
}
