using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0)][InlineData(1)][InlineData(2)]
    public Task EmptyModalResultsDoNotOfferAReconstructionThatDoesNotExist(int path) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        FrameworkElement view = path == 0 ? new ModalAnalysisView() : new CommonCurrentPanel();
        var window = new Window { DataContext = vm, Content = view, Width = 960, Height = 700,
            Left = -10000, Top = -10000, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(path));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            window.Show(); await Idle();
            var selector = path == 0 ? ViewerChildren(view).OfType<ComboBox>().Single(c => c.GetBindingExpression(ItemsControl.ItemsSourceProperty)?.ParentBinding.Path.Path == "SingleModalResults") :
                (ComboBox)view.FindName("ResultSelector");
            Assert.NotEmpty(selector.Items); Assert.True(selector.SelectedIndex >= 0);
            if (path == 0) vm.ClearAnalysisCommand.Execute(null);
            else if (path == 1) vm.ClearSharedAdvancedCommand.Execute(null);
            else vm.ClearPolyCommand.Execute(null);
            await Idle();
            Assert.Empty(selector.Items); Assert.Equal(-1, selector.SelectedIndex);
            if (path != 0)
            {
                Assert.False(selector.IsEnabled); Assert.Null(vm.SelectedCommonResultKind);
                Assert.False(vm.ExportCommonCurrentCommand.CanExecute(null));
            }
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage); await Idle();
            Assert.NotEmpty(selector.Items); Assert.True(selector.IsEnabled); Assert.True(selector.SelectedIndex >= 0);
            vm.NewProject(); await Idle(); Assert.Empty(selector.Items); Assert.Equal(-1, selector.SelectedIndex);
        }
        finally { vm.NewProject(); window.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });

    [Theory][InlineData(0)][InlineData(1)][InlineData(2)][InlineData(3)][InlineData(4)]
    public Task ReturningFromAnotherPageKeepsModalResultsScrollPosition(int path) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm) { Width = 960, Height = 700, Left = -10000, Top = -10000,
            WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false };
        var single = path is 0 or 4;
        try
        {
            var local = SharedModalFixture.Create();
            var project = path == 3 ? new ModalProject(local, local[0].Definition.Id, sharedModal: SharedModalFixture.Exact(local)) :
                path == 4 ? new ModalProject([local[2]], local[2].Definition.Id) : ModalPlotFixture.Create(path);
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), project);
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            if (path == 4)
            {
                vm.AnalysisMethod = vm.AnalysisMethods[1]; vm.AnalysisMinimum = "95"; vm.AnalysisMaximum = "205"; vm.AnalysisSeeds = "120,175";
                await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
            }
            vm.SelectedTab = single ? 2 : 7; if (!single) vm.CommonWorkflowStep = 2;
            window.Show(); await Idle();
            var view = single ? (FrameworkElement)ViewerChildren(window).OfType<ModalAnalysisView>().Single() : ViewerChildren(window).OfType<SharedModalView>().Single();
            var scroll = (ScrollViewer)view.FindName(single ? "ResultsScroll" : "CommonContent");
            if (!single)
            {
                UserControl panel = path == 3 ? ViewerChildren(view).OfType<LocalSharedResultPanel>().Single() : ViewerChildren(view).OfType<CommonCurrentPanel>().Single();
                ((TabControl)panel.FindName("ResultTabs")).SelectedIndex = 1; await Idle();
            }
            Assert.True(scroll.ScrollableHeight > 50, $"Expected scrollable content for method {path}");
            scroll.ScrollToVerticalOffset(scroll.ScrollableHeight * .7); await Idle();
            var offset = scroll.VerticalOffset; Assert.True(offset > 30);
            for (var i = 0; i < 3; i++)
            {
                vm.SelectedTab = i % 2 == 0 ? 6 : 0; await Idle();
                vm.SelectedTab = single ? 2 : 7; await Idle();
                Assert.Equal(offset, scroll.VerticalOffset, 5);
            }
            if (single)
            {
                vm.SelectedTab = 6; await Idle();
                vm.AnalysisMethod = vm.AnalysisMethods[path == 0 ? 1 : 2];
                vm.SelectedTab = 2; await Idle(); Assert.Equal(0, scroll.VerticalOffset);
            }
            Assert.Equal(0, hardware.OpenCalls);
        }
        finally { vm.NewProject(); window.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });
}
