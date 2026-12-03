using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateRefinementResultNavigation(MainWindowViewModel vm, MainWindow window, int path, string output, List<string> images)
    {
        foreach (var kind in path == 2 ? new[] { 2 } : new[] { 1, 2 })
        {
            var input = Path.Combine(output, $"refinement-view-{path}-{kind}.mtproj");
            await new ProjectStore().SaveFileAsync(input, path == 0 ? ModalFocusFixture.Single() : ModalFocusFixture.Common(path == 2));
            Require(await vm.OpenProjectAsync(input), vm.ErrorMessage);
            if (path == 0 && kind == 1) await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 0) await vm.FitRealModalAsync();
            else if (kind == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 1) await vm.RefineSharedRealAsync();
            else await vm.FitMatrixDynamicsAsync();
            Require(!vm.HasError, vm.ErrorMessage);
            vm.SelectedTab = path == 0 ? 2 : 7; vm.CommonWorkflowStep = 2;
            await Idle();
            var command = path == 0 ? kind == 1 ? vm.ViewSingleComplexResultCommand : vm.ViewSingleRealResultCommand :
                kind == 1 ? vm.ViewCommonComplexResultCommand : vm.ViewCommonRealResultCommand;
            foreach (var width in new[] { 1200, 760 })
            {
                window.Width = width; window.Height = width == 760 ? 600 : 820;
                FrameworkElement target;
                if (path == 0)
                {
                    vm.SelectSingleModalResult(SingleModalResultKind.Original);
                    var single = Descendants(window).OfType<ModalAnalysisView>().Single();
                    ((TabItem)single.FindName(kind == 1 ? "SingleRefinementPanel" : "RealDynamicsPanel")).IsSelected = true;
                    target = (FrameworkElement)single.FindName("CurrentParametersPanel");
                }
                else
                {
                    vm.SelectCommonResult(CommonModalResultKind.Original);
                    var current = Descendants(window).OfType<CommonCurrentPanel>().Single();
                    ((TabControl)current.FindName("ResultTabs")).SelectedIndex = 1;
                    if (path == 2) vm.MatrixDynamicsExpanded = true;
                    else ((Expander)Descendants(window).OfType<AdvancedSharedPanel>().Single().FindName(kind == 1 ? "RefinementPanel" : "RealRefinementPanel")).IsExpanded = true;
                    target = current;
                }
                await Idle();
                var button = Descendants(window).OfType<Button>().Single(b => b.IsVisible && ReferenceEquals(b.Command, command));
                button.BringIntoView(); await Idle();
                Require(button.IsEnabled && Equals(button.Content, "查看精修结果"), "Refinement view shortcut missing or disabled");
                Require(((WrapPanel)button.Parent).Children.OfType<Button>().TakeLast(4).Select(b => b.Content?.ToString()).SequenceEqual(
                    new[] { "取消计算", "查看精修结果", "导出精修…", "移除本类精修" }), "Refinement action order differs between panels");
                var settings = Path.Combine(output, $"refinement-view-{path}-{kind}-settings-{width}.png");
                await RenderVersionWindow(window, settings, width, (int)window.Height); images.Add(settings);
                ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke(); await Idle();
                Require(path == 0 ? (int)vm.SelectedSingleModalResultKind! == kind : (int)vm.SelectedCommonResultKind! == kind, "Shortcut selected another result");
                if (target is CommonCurrentPanel panel) Require(((TabControl)panel.FindName("ResultTabs")).SelectedIndex == 0, "Shortcut did not open parameters");
                var bounds = target.TransformToAncestor((FrameworkElement)window.Content).TransformBounds(new Rect(target.RenderSize));
                Require(bounds.Top >= 0 && bounds.Top < window.Height - 100, "Result shortcut did not scroll parameters into view");
                var result = Path.Combine(output, $"refinement-view-{path}-{kind}-result-{width}.png");
                await RenderVersionWindow(window, result, width, (int)window.Height); images.Add(result);
            }
            if (path == 2)
            {
                var panel = Descendants(window).OfType<MatrixDynamicsPanel>().Single();
                Require(panel.FindName("Parameters") is null && !Descendants(panel).OfType<OxyPlot.Wpf.PlotView>().Any(), "Matrix refinement still contains an independent result view");
            }
            (path == 0 ? kind == 1 ? vm.ClearSingleRefinementCommand : vm.ClearRealModalCommand : vm.ClearCommonRefinementCommand).Execute(null);
            await Idle();
            Require(!command.CanExecute(null), "Removed refinement is still available for viewing");
        }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    }
}
