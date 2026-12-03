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
    private static async Task ValidateSingleMethodNavigation(MainWindowViewModel vm, MainWindow window, string output, List<string> images)
    {
        var path = Path.Combine(output, "single-method-navigation.mtproj");
        await new ProjectStore().SaveFileAsync(path, ModalFocusFixture.Single()); Require(await vm.OpenProjectAsync(path), vm.ErrorMessage);
        vm.AnalysisMethod = vm.AnalysisMethods[0]; vm.AnalysisMinimum = "55"; vm.AnalysisMaximum = "90";
        await vm.RunAnalysisAsync(); Require(vm.HasLocalAnalysisResult && !vm.HasError, vm.ErrorMessage);
        await Idle(); var panel = Descendants(window).OfType<ModalAnalysisView>().Single();
        var selector = (ComboBox)panel.FindName("MethodSelector");
        var low = Descendants(panel).OfType<TextBox>().Single(t => AutomationProperties.GetName(t) == "拟合起始频率");
        using var viewer = new SingleComparisonModel(vm);
        foreach (var width in new[] { 1200, 760 })
        {
            window.Width = width; window.Height = width == 760 ? 600 : 820;
            selector.SelectedItem = vm.AnalysisMethods[0]; await Idle();
            low.Text = "55.25";
            selector.SelectedItem = vm.AnalysisMethods[2]; await Idle();
            low.Text = "advanced draft";
            selector.SelectedItem = vm.AnalysisMethods[0]; await Idle();
            Require(low.Text == "55.25" && vm.HasLocalAnalysisResult && viewer.Modes.Count == 1, "Method switch mixed the draft and result");
            selector.SelectedItem = vm.AnalysisMethods[1]; await Idle();
            Require(viewer.Cards.Count == 0 && !vm.HasAnalysisResult, "Uncomputed joint method shows old curves");
            low.Text = "joint draft";
            selector.SelectedItem = vm.AnalysisMethods[2]; await Idle();
            Require(low.Text == "advanced draft" && viewer.Modes.Count == vm.CurrentModalParameters.Count, "Advanced draft was overwritten");
            selector.SelectedItem = vm.AnalysisMethods[0]; await Idle();
            var shot = Path.Combine(output, $"single-method-draft-{width}.png");
            selector.BringIntoView(); await RenderVersionWindow(window, shot, width, (int)window.Height); images.Add(shot);
        }
        Require(viewer.PrepareExport(), "Cannot export local selection");
        var before = Path.Combine(output, "navigation-before.csv"); Require(await vm.ExportResultsAsync(before), vm.ErrorMessage);
        vm.SelectedTab = 2; Require(await vm.SaveProjectAsync(path) && await vm.OpenProjectAsync(path), vm.ErrorMessage); await Idle();
        Require(selector.SelectedIndex == 0 && low.Text == "55" && viewer.Modes.Count == 1, "Saved method or applied band was not restored");
        var reopened = Path.Combine(output, "single-method-reopened.png"); await RenderVersionWindow(window, reopened, 1200, 820); images.Add(reopened);
        Require(viewer.PrepareExport(), "Cannot export reopened method"); var after = Path.Combine(output, "navigation-after.csv");
        Require(await vm.ExportResultsAsync(after), vm.ErrorMessage);
        Require(await File.ReadAllTextAsync(before) == await File.ReadAllTextAsync(after), "Navigation changed exported parameters");
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    }
}
