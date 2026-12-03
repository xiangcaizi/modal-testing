using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using ModalTesting.Core.Models;
using OxyPlot;
using OxyPlot.Annotations;

internal static partial class Program
{
    private static async Task ValidateCommonViewerMethods(MainWindowViewModel vm, MainWindow window, string output, List<string> images)
    {
        var local = SharedModalFixture.Create(); var shared = ModalFocusFixture.Common(false); var matrix = ModalFocusFixture.Common(true);
        var path = Path.Combine(output, "viewer-all-methods.mtproj");
        await new ProjectStore().SaveFileAsync(path, new(local.Concat(shared.Measurements).Concat(matrix.Measurements), local[0].Definition.Id,
            sharedModal: SharedModalFixture.Exact(local), advancedSharedModal: shared.AdvancedSharedModal, polyreference: matrix.Polyreference));
        Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); vm.SelectedTab = 7; vm.CommonWorkflowStep = 2;
        var view = Descendants(window).OfType<SharedModalView>().Single();
        var method = (ComboBox)view.FindName("MethodSelector");
        var localPanel = Descendants(window).OfType<LocalSharedResultPanel>().Single();
        var commonPanel = Descendants(window).OfType<CommonCurrentPanel>().Single();
        ModalComparisonWindow? viewer = null;
        try
        {
            foreach (var id in new[] { 0, 1, 2, 0 })
            {
                method.SelectedItem = vm.CommonMethods[id]; await Idle();
                UserControl panel = id == 0 ? localPanel : commonPanel;
                ((TabControl)panel.FindName("ResultTabs")).SelectedIndex = 1;
                ((Button)panel.FindName("OpenComparison")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle();
                var opened = window.OwnedWindows.OfType<ModalComparisonWindow>().Single();
                Require(viewer is null || ReferenceEquals(viewer, opened), "Common methods created separate viewers"); viewer = opened;
                Require(!viewer.ShowInTaskbar, "Common viewer must use the same owned-window taskbar behavior as the single viewer");
                Require(viewer.Model.Cards.Count == (id == 0 ? local.Length : vm.CommonChannels.Count), "Viewer kept another method's channels");
                var result = (ComboBox)viewer.FindName("CurrentResult");
                Require(result.SelectedIndex >= 0 && ((ModalPlotChoice)result.SelectedItem).Key == viewer.Model.SelectedResultKey, "Viewer result selector disagrees with current method");
                ((ComboBox)viewer.FindName("SelectedMode")).SelectedItem = viewer.Model.Modes.Last(); await Idle();
                Require(viewer.Model.SelectedMode!.Number == (id == 0 ? vm.SelectedSharedMode!.Number : vm.CommonMode!.Number), "Viewer and parameter table mode differ");
                if (id == 0) vm.SelectedSharedPoint = vm.SharedPoints.Last(); else vm.CommonChannel = vm.CommonChannels.Last();
                var selectedMode = viewer.Model.SelectedModeKey;
                var selectedChannel = id == 0 ? vm.SelectedSharedPoint!.Id : vm.CommonChannelId;
                var range = viewer.Model.FrequencyRange!.Value;
                viewer.Model.Cards[0].Primary.Axes[0].Zoom(range.Low + 1, range.High - 1);
                var pagePlot = id == 0 ? vm.SharedFitPlot! : vm.CommonFitPlot!;
                pagePlot.Axes[0].Zoom(range.Low + 2, range.High - 2);
                Require(await vm.SaveProjectAsync(path) && await vm.OpenProjectAsync(path), vm.ErrorMessage); await Idle();
                Require(viewer.Model.SelectedModeKey == selectedMode, "Reopening all-method project changed the viewed mode");
                Require((id == 0 ? vm.SelectedSharedPoint!.Id : vm.CommonChannelId) == selectedChannel, "Reopening changed the viewed FRF channel");
                var table = (DataGrid)panel.FindName("Parameters");
                Require((table.CurrentCell.Item switch { SharedModeRow row => row.Number, CommonModalParameter row => row.Number, _ => -1 }) == viewer.Model.SelectedMode!.Number,
                    "Reopened parameter row does not follow the viewer");
                pagePlot = id == 0 ? vm.SharedFitPlot! : vm.CommonFitPlot!; ((IPlotModel)pagePlot).Update(true);
                Require(Math.Abs(pagePlot.Axes[0].ActualMinimum - range.Low - 2) < 1e-8 && Math.Abs(pagePlot.Axes[0].ActualMaximum - range.High + 2) < 1e-8,
                    "Reopening reset the main-page frequency zoom");
                Require(pagePlot.Annotations.OfType<LineAnnotation>().Single(a => Equals(a.Tag, "result-mode")).X == viewer.Model.SelectedMode.FrequencyHz,
                    "Reopened curve marker does not follow the viewed mode");
                if (id != 0 || images.All(p => !p.EndsWith("common-method-0-760.png")))
                    foreach (var width in new[] { 1200, 760 })
                    {
                        var shot = Path.Combine(output, $"common-method-{id}-{width}.png");
                        await RenderVersionWindow(viewer, shot, width, width == 760 ? 600 : 820); images.Add(shot);
                    }
                ModalComparisonWindow.ExportCurrentCommand.Execute(null, viewer); await Idle();
                Require(!viewer.IsVisible && vm.SelectedTab == 6, "Export did not return to the export page");
                Require(vm.SelectedExportSource!.Kind == (id == 0 ? ExportSource.SharedModes : id == 1 ? ExportSource.AdvancedSharedModes : ExportSource.PolyreferenceModes), "Export uses another method");
                vm.SelectedTab = 7;
            }
            Require(await vm.SaveProjectAsync(path) && await vm.OpenProjectAsync(path), vm.ErrorMessage); await Idle();
            Require(vm.CommonMethod.Id == 0 && viewer!.Model.Cards.Count == local.Length, "Reopening lost the active local method");
            vm.ClearSharedCommand.Execute(null); await Idle();
            Require(viewer!.Model.Cards.Count == 0 && !viewer.Model.PrepareExport(), "Cleared method kept old curves or export");
        }
        finally { viewer?.Close(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); viewer?.UpdateLayout(); }
    }
}
