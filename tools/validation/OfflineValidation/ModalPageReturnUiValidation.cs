using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateModalPageReturn(MainWindowViewModel vm, Window owner, int path, string output, List<string> images)
    {
        var single = path is 0 or 4;
        var prefix = path switch { 0 => "single", 1 => "shared", 2 => "matrix", 3 => "local-common", _ => "local-single" };
        var local = SharedModalFixture.Create();
        var project = path == 3 ? new ModalProject(local, local[0].Definition.Id, sharedModal: SharedModalFixture.Exact(local)) :
            path == 4 ? new ModalProject([local[2]], local[2].Definition.Id) : ModalPlotFixture.Create(path);
        var file = Path.Combine(output, prefix + "-page-return.mtproj");
        await new ProjectStore().SaveFileAsync(file, project);
        Require(await vm.OpenProjectAsync(file), vm.ErrorMessage);
        if (path == 4)
        {
            vm.AnalysisMethod = vm.AnalysisMethods[1]; vm.AnalysisMinimum = "95"; vm.AnalysisMaximum = "205"; vm.AnalysisSeeds = "120,175";
            await vm.RunAnalysisAsync(); Require(!vm.HasError, vm.ErrorMessage);
        }
        vm.SelectedTab = single ? 2 : 7; if (!single) vm.CommonWorkflowStep = 2;
        await Idle();
        FrameworkElement view = single ? Descendants(owner).OfType<ModalAnalysisView>().Single() : Descendants(owner).OfType<SharedModalView>().Single();
        var scroll = (ScrollViewer)view.FindName(single ? "ResultsScroll" : "CommonContent");
        if (!single)
        {
            UserControl panel = path == 3 ? Descendants(view).OfType<LocalSharedResultPanel>().Single() : Descendants(view).OfType<CommonCurrentPanel>().Single();
            ((TabControl)panel.FindName("ResultTabs")).SelectedIndex = 1;
        }
        foreach (var width in new[] { 960, 760 })
        {
            owner.Width = width; owner.Height = width == 760 ? 600 : 700; await Idle();
            Require(scroll.ScrollableHeight > 50, "Modal page-return fixture needs a scrollable page");
            scroll.ScrollToVerticalOffset(scroll.ScrollableHeight * .7); await Idle();
            var offset = scroll.VerticalOffset;
            for (var i = 0; i < 3; i++)
            {
                vm.SelectedTab = i % 2 == 0 ? 6 : 0; await Idle();
                vm.SelectedTab = single ? 2 : 7; await Idle();
                Require(Math.Abs(offset - scroll.VerticalOffset) < 1e-5, $"{prefix} page return reset reading position");
            }
            var shot = Path.Combine(output, $"{prefix}-page-return-{width}.png");
            await RenderVersionWindow(owner, shot, width, width == 760 ? 600 : 700); images.Add(shot);
        }
        await ValidateModalPageZoom(vm, owner, view, path, output, images);
        if (path < 3)
        {
            var selector = single ? Descendants(view).OfType<ComboBox>().Single(c => c.GetBindingExpression(ItemsControl.ItemsSourceProperty)?.ParentBinding.Path.Path == "SingleModalResults") :
                (ComboBox)Descendants(view).OfType<CommonCurrentPanel>().Single().FindName("ResultSelector");
            if (single) vm.ClearAnalysisCommand.Execute(null);
            else if (path == 1) vm.ClearSharedAdvancedCommand.Execute(null);
            else vm.ClearPolyCommand.Execute(null);
            if (!single) vm.CommonWorkflowStep = 2;
            await Idle();
            Require(selector.Items.Count == 0 && selector.SelectedIndex == -1, "Cleared result offers a nonexistent reconstruction");
            if (!single) Require(!selector.IsEnabled && vm.SelectedCommonResultKind is null, "Empty common result selector remains active");
            scroll.ScrollToTop(); await Idle();
            var shot = Path.Combine(output, prefix + "-empty-result-selector.png");
            await RenderVersionWindow(owner, shot, 960, 700); images.Add(shot);
        }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); owner.UpdateLayout(); }
    }
}
