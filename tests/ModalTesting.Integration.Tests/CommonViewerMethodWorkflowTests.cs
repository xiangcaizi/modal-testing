using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.Views;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Annotations;

namespace ModalTesting.Integration.Tests;

public sealed partial class CommonCurrentWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task CommonViewerFollowsLocalSharedAndMatrixMethodsAndExportsTheDisplayedResult(bool spectral)
    {
        var local = SharedModalFixture.Create(spectral: spectral);
        var shared = SharedProject.Value; var matrix = MatrixProject.Value;
        var path = FilePath("all-common-methods.mtproj");
        await new ProjectStore().SaveFileAsync(path, new(local.Concat(shared.Measurements).Concat(matrix.Measurements), local[0].Definition.Id,
            sharedModal: SharedModalFixture.Exact(local, spectral: spectral), advancedSharedModal: shared.AdvancedSharedModal, polyreference: matrix.Polyreference));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
        using var viewer = new CommonComparisonModel(vm);
        try
        {
            var iteration = 0;
            foreach (var method in new[] { 0, 1, 2, 0 })
            {
                iteration++;
                vm.CommonMethod = vm.CommonMethods[method];
                var expected = method == 0 ? vm.SharedModal!.Input.Channels.Select(c => c.Definition.Id) : vm.CommonChannels.Select(c => c.Definition.Id);
                Assert.Equal(expected, viewer.Cards.Select(c => c.Channel.Definition.Id));
                Assert.NotEmpty(viewer.Results); Assert.NotEmpty(viewer.Modes);
                viewer.SelectedMode = viewer.Modes.Last();
                if (method == 0) vm.SelectedSharedPoint = vm.SharedPoints.Last();
                else vm.CommonChannel = vm.CommonChannels.Last();
                Assert.Equal(viewer.SelectedMode!.Number, method == 0 ? vm.SelectedSharedMode!.Number : vm.CommonMode!.Number);
                foreach (var result in viewer.Results.ToArray())
                {
                    viewer.SelectedResultKey = result.Key;
                    Assert.Equal(result.Key, viewer.SelectedResultKey);
                    Assert.True(viewer.PrepareExport());
                    Assert.Equal(method switch { 0 => ExportSource.SharedModes, 1 => ExportSource.AdvancedSharedModes, _ => ExportSource.PolyreferenceModes }, vm.SelectedExportSource!.Kind);
                    var before = FilePath($"method-{iteration}-{method}-{result.Key}-before.csv");
                    Assert.True(await vm.ExportResultsAsync(before), vm.ErrorMessage);
                    var range = viewer.FrequencyRange!.Value;
                    viewer.Cards[0].Primary.Axes[0].Zoom(range.Low + 1, range.High - 1);
                    var zoom = viewer.FrequencyRange;
                    var pagePlot = method == 0 ? vm.SharedFitPlot! : vm.CommonFitPlot!;
                    pagePlot.Axes[0].Zoom(range.Low + 2, range.High - 2);
                    pagePlot.Axes[1].Zoom(-.0007, .0009);
                    var selectedMode = viewer.SelectedModeKey;
                    var selectedChannel = method == 0 ? vm.SelectedSharedPoint!.Id : vm.CommonChannelId;
                    Assert.True(await vm.SaveProjectAsync(path), vm.ErrorMessage);
                    Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
                    Assert.Equal(method, vm.CommonMethod.Id); Assert.Equal(result.Key, viewer.SelectedResultKey);
                    Assert.Equal(selectedMode, viewer.SelectedModeKey);
                    Assert.Equal(selectedChannel, method == 0 ? vm.SelectedSharedPoint!.Id : vm.CommonChannelId);
                    pagePlot = method == 0 ? vm.SharedFitPlot! : vm.CommonFitPlot!;
                    ((IPlotModel)pagePlot).Update(true);
                    Assert.Equal(range.Low + 2, pagePlot.Axes[0].ActualMinimum, 8);
                    Assert.Equal(-.0007, pagePlot.Axes[1].ActualMinimum);
                    Assert.Equal(.0009, pagePlot.Axes[1].ActualMaximum);
                    Assert.Equal(range.High - 2, pagePlot.Axes[0].ActualMaximum, 8);
                    Assert.Equal(viewer.SelectedMode!.FrequencyHz, Assert.Single(pagePlot.Annotations.OfType<LineAnnotation>(), a => Equals(a.Tag, "result-mode")).X);
                    if (method != 0) Assert.All(vm.CommonComponents, component => Assert.Equal(viewer.SelectedMode.Number, component.Number));
                    Assert.Equal(zoom, viewer.FrequencyRange);
                    Assert.Equal(expected, viewer.Cards.Select(c => c.Channel.Definition.Id));
                    Assert.True(viewer.PrepareExport());
                    var after = FilePath($"method-{iteration}-{method}-{result.Key}-after.csv");
                    Assert.True(await vm.ExportResultsAsync(after), vm.ErrorMessage);
                    Assert.Equal(await File.ReadAllTextAsync(before), await File.ReadAllTextAsync(after));
                }
            }
            vm.ClearSharedCommand.Execute(null);
            Assert.Empty(viewer.Cards); Assert.Empty(viewer.Modes); Assert.Empty(viewer.Results); Assert.Null(viewer.SelectedResultKey);
            Assert.False(viewer.PrepareExport()); Assert.False(viewer.CanCompareOriginal);
            vm.CommonMethod = vm.CommonMethods[1]; Assert.NotEmpty(viewer.Cards);
            vm.NewProject(); Assert.Empty(viewer.Cards); Assert.Null(viewer.SelectedResultKey);
        }
        finally { vm.DisposeSignals(); }
    }
}

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task CommonResultButtonsReuseTheSameWindowAcrossAllMethods() => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var owner = new MainWindow(vm) { Left = -10000, Top = -10000, WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false, ShowInTaskbar = false };
        try
        {
            var local = SharedModalFixture.Create(); var shared = ModalFocusFixture.Common(false); var matrix = ModalFocusFixture.Common(true);
            await new ProjectStore().SaveFileAsync(files.Path("all.mtproj"), new(local.Concat(shared.Measurements).Concat(matrix.Measurements), local[0].Definition.Id,
                sharedModal: SharedModalFixture.Exact(local), advancedSharedModal: shared.AdvancedSharedModal, polyreference: matrix.Polyreference));
            Assert.True(await vm.OpenProjectAsync(files.Path("all.mtproj")), vm.ErrorMessage);
            vm.SelectedTab = 7; vm.CommonWorkflowStep = 2; vm.CommonMethod = vm.CommonMethods[0]; owner.Show(); await Idle();
            var localPanel = ViewerChildren(owner).OfType<LocalSharedResultPanel>().Single();
            var commonPanel = ViewerChildren(owner).OfType<CommonCurrentPanel>().Single();
            Open(localPanel); await Idle(); var viewer = Assert.Single(owner.OwnedWindows.OfType<ModalComparisonWindow>());
            Assert.False(viewer.ShowInTaskbar);
            viewer.Model.Presentation = "相位";
            foreach (var method in new[] { 1, 2, 0 })
            {
                vm.CommonMethod = vm.CommonMethods[method]; await Idle();
                var count = method == 0 ? local.Length : vm.CommonChannels.Count;
                Assert.Equal(count, viewer.Model.Cards.Count);
                Assert.Equal("相位", viewer.Model.Presentation);
                var selector = (ComboBox)viewer.FindName("CurrentResult");
                Assert.True(selector.SelectedIndex >= 0); Assert.Equal(viewer.Model.SelectedResultKey, ((ModalPlotChoice)selector.SelectedItem).Key);
                viewer.Model.SelectedMode = viewer.Model.Modes.Last();
                if (method == 0) vm.SelectedSharedPoint = vm.SharedPoints.Last();
                else vm.CommonChannel = vm.CommonChannels.Last();
                var selectedMode = viewer.Model.SelectedModeKey;
                var selectedChannel = method == 0 ? vm.SelectedSharedPoint!.Id : vm.CommonChannelId;
                Assert.True(await vm.SaveProjectAsync(files.Path("all.mtproj")), vm.ErrorMessage);
                Assert.True(await vm.OpenProjectAsync(files.Path("all.mtproj")), vm.ErrorMessage); await Idle();
                Assert.Equal(selectedMode, viewer.Model.SelectedModeKey);
                Assert.Equal(selectedChannel, method == 0 ? vm.SelectedSharedPoint!.Id : vm.CommonChannelId);
                var parameterTable = (DataGrid)(method == 0 ? localPanel.FindName("Parameters") : commonPanel.FindName("Parameters"));
                Assert.Equal(viewer.Model.SelectedMode!.Number, parameterTable.CurrentCell.Item switch { SharedModeRow row => row.Number, CommonModalParameter row => row.Number, _ => -1 });
                Open(method == 0 ? localPanel : commonPanel); await Idle();
                Assert.Same(viewer, Assert.Single(owner.OwnedWindows.OfType<ModalComparisonWindow>()));
                ModalComparisonWindow.ExportCurrentCommand.Execute(null, viewer); await Idle();
                Assert.False(viewer.IsVisible); Assert.Equal(6, vm.SelectedTab);
                Assert.Equal(method switch { 0 => ExportSource.SharedModes, 1 => ExportSource.AdvancedSharedModes, _ => ExportSource.PolyreferenceModes }, vm.SelectedExportSource!.Kind);
                vm.SelectedTab = 7; Open(method == 0 ? localPanel : commonPanel); await Idle();
                Assert.True(viewer.IsVisible); Assert.Same(viewer, Assert.Single(owner.OwnedWindows.OfType<ModalComparisonWindow>()));
            }
            viewer.Close(); await Idle(); Assert.Empty(owner.OwnedWindows.OfType<ModalComparisonWindow>());
            Open(localPanel); await Idle(); var reopened = Assert.Single(owner.OwnedWindows.OfType<ModalComparisonWindow>());
            Assert.NotSame(viewer, reopened); Assert.NotEmpty(reopened.Model.Cards);
            vm.ClearSharedCommand.Execute(null); await Idle();
            Assert.Empty(reopened.Model.Cards); Assert.False(((Button)reopened.FindName("ExportCurrentResult")).IsEnabled);
            vm.NewProject(); await Idle(); Assert.Equal(-1, ((ComboBox)reopened.FindName("CurrentResult")).SelectedIndex);
            Assert.Equal(0, hardware.OpenCalls);
        }
        finally { vm.NewProject(); foreach (Window child in owner.OwnedWindows.Cast<Window>().ToArray()) child.Close(); owner.DataContext = null; owner.Close(); vm.DisposeSignals(); }
        static void Open(UserControl panel)
        {
            ((TabControl)panel.FindName("ResultTabs")).SelectedIndex = 1;
            ((Button)panel.FindName("OpenComparison")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); owner.UpdateLayout(); }
    });
}
