using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateModalViewerActions(MainWindowViewModel vm, Window owner, int path, string output, List<string> images)
    {
        var prefix = path == 0 ? "single" : path == 1 ? "shared" : "matrix";
        var file = Path.Combine(output, prefix + "-viewer-actions.mtproj");
        await new ProjectStore().SaveFileAsync(file, ModalPlotFixture.Create(path));
        Require(await vm.OpenProjectAsync(file), vm.ErrorMessage);
        if (path == 0) await vm.FitRealModalAsync();
        else if (path == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
        else await vm.FitMatrixDynamicsAsync();
        Require(!vm.HasError, vm.ErrorMessage);
        Require(await vm.SaveProjectAsync(file), vm.ErrorMessage);
        vm.SelectedTab = path == 0 ? 2 : 7; vm.CommonWorkflowStep = 2;
        var viewer = new ModalComparisonWindow(path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm)) { Owner = owner };
        PrepareOffscreen(viewer); viewer.Show();
        try
        {
            var save = (Button)viewer.FindName("SaveProject");
            var export = (Button)viewer.FindName("ExportCurrentResult");
            var close = Descendants(viewer).OfType<Button>().Single(b => b.Command == ApplicationCommands.Close);
            var state = (TextBlock)viewer.FindName("ProjectState");
            var failure = (TextBlock)viewer.FindName("SaveFailure");
            vm.SelectedCurve = vm.Curves.Single(c => c.Kind == CurveKind.Phase); await Idle();
            Require(vm.IsDirty && state.Text == vm.ProjectState && save.IsEnabled, "Viewer did not expose the unsaved project");
            await Invoke(save);
            Require(!vm.IsDirty && !vm.HasError && state.Text == vm.ProjectState, "Viewer save did not update the project state");
            if (path == 0)
            {
                vm.SelectedCurve = vm.Curves.Single(c => c.Kind == CurveKind.Real);
                using (var locked = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    await Invoke(save);
                    Require(vm.IsDirty && failure.IsVisible && viewer.SaveError.Contains("无法保存工程"), "Save failure was hidden from the viewer");
                    await Shot("save-failed", 720, 540);
                }
                await Invoke(save);
                Require(!vm.IsDirty && !vm.HasError && !failure.IsVisible, "Retry did not recover the save state");
            }
            var forms = Descendants(viewer).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "联动曲线形式");
            forms.SelectedItem = "虚部";
            ((ComboBox)viewer.FindName("SelectedMode")).SelectedItem = viewer.Model.Modes.Last(); await Idle();
            var key = viewer.Model.SelectedModeKey;
            var kind = viewer.Model.SelectedResultKey;
            viewer.Model.Cards[0].Primary.Axes[0].Zoom(26, 31); viewer.Model.Cards[0].Primary.InvalidatePlot(false);
            await Shot("saved", 760, 600);
            await Invoke(export);
            Require(!viewer.IsVisible && vm.SelectedTab == 6, "Export did not return to the main export page");
            Require(vm.SelectedExportSource!.Kind == (path == 0 ? ExportSource.AdvancedModes : path == 1 ? ExportSource.AdvancedSharedModes : ExportSource.PolyreferenceModes)
                && vm.SelectedExportContentKind == (path == 0 ? ExportContent.DynamicsParameters : ExportContent.CommonParameters)
                && viewer.Model.SelectedResultKey == kind, "Export changed the current result");
            var image = Path.Combine(output, prefix + "-viewer-actions-export.png");
            await RenderVersionWindow(owner, image, 960, 700); images.Add(image);
            viewer.ShowForReview(); await Idle();
            Require(viewer.IsVisible && viewer.Model.Presentation == "虚部" && viewer.Model.SelectedModeKey == key,
                "Returning from export lost the viewer state");
            Require(Math.Abs(viewer.Model.Cards[0].Primary.Axes[0].ActualMinimum - 26) < 1e-8
                && Math.Abs(viewer.Model.Cards[0].Primary.Axes[0].ActualMaximum - 31) < 1e-8, "Returning from export lost the zoom");
            await Shot("returned", 720, 540);
            await Invoke(close);
            Require(viewer.DataContext is null && owner.IsLoaded, "Closing the viewer affected the owning project");

            async Task Shot(string suffix, int width, int height)
            {
                var shot = Path.Combine(output, prefix + "-viewer-actions-" + suffix + ".png");
                await RenderVersionWindow(viewer, shot, width, height); images.Add(shot);
                foreach (var button in new[] { save, export, close })
                {
                    var corner = button.TranslatePoint(new Point(button.ActualWidth, button.ActualHeight), (UIElement)viewer.Content);
                    Require(button.IsVisible && corner.X <= ((FrameworkElement)viewer.Content).ActualWidth && corner.Y <= ((FrameworkElement)viewer.Content).ActualHeight,
                        "Viewer footer actions are clipped");
                }
            }
        }
        finally { viewer.Close(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); owner.UpdateLayout(); viewer.UpdateLayout(); }
        async Task Invoke(Button button)
        {
            ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();
            await Idle(); while (vm.IsBusy) await Task.Delay(10); await Idle();
        }
    }
}
