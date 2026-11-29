using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Threading;
using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.Storage.Exports;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0)][InlineData(1)][InlineData(2)]
    public Task ModalViewerResetsScrollForAnotherInput(int path) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        ModalComparisonWindow? window = null;
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(path, longLabels: true));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            if (path == 0) await vm.FitRealModalAsync();
            else if (path == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            else await vm.FitMatrixDynamicsAsync();
            Assert.False(vm.HasError, vm.ErrorMessage);
            window = new(path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm))
            { Width = 720, Height = 540, Left = -10000, Top = -10000, WindowStyle = WindowStyle.None,
                WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
            window.Show(); await Idle();
            var viewport = (ScrollViewer)window.FindName("PlotViewport");
            viewport.ScrollToBottom(); await Idle(); Assert.True(viewport.VerticalOffset > 10);
            await new ProjectStore().SaveFileAsync(files.Path("another.mtproj"), ModalPlotFixture.Create(path, longLabels: true));
            Assert.True(await vm.OpenProjectAsync(files.Path("another.mtproj")), vm.ErrorMessage); await Idle();
            Assert.Equal(0, viewport.VerticalOffset);
            var results = ViewerChildren(window).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "联动窗口当前结果");
            Assert.True(results.SelectedIndex >= 0, "The current result selector became blank after opening another input");
            Assert.Equal(window.Model.SelectedResultKey, ((ModalPlotChoice)results.SelectedItem).Key);
            vm.NewProject(); await Idle(); Assert.Equal(-1, results.SelectedIndex); Assert.Null(results.SelectedItem);
            Assert.Equal(0, hardware.OpenCalls);
        }
        finally { window?.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window?.UpdateLayout(); }
    });

    [Fact]
    public Task ModalViewerResizeKeepsTheViewedMatrixChannelVisible() => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        ModalComparisonWindow? window = null;
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(2));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            window = new(new CommonComparisonModel(vm))
            { Width = 720, Height = 540, Left = -10000, Top = -10000, WindowStyle = WindowStyle.None,
                WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
            window.Show(); await Idle();
            var viewport = (ScrollViewer)window.FindName("PlotViewport"); var cards = (ItemsControl)window.FindName("PlotCards");
            var second = (FrameworkElement)cards.ItemContainerGenerator.ContainerFromIndex(1);
            viewport.ScrollToVerticalOffset(second.TranslatePoint(new Point(), cards).Y); await Idle();
            Assert.InRange(second.TranslatePoint(new Point(), viewport).Y, -1, 1);
            window.Width = 1280; await Idle();
            second = (FrameworkElement)cards.ItemContainerGenerator.ContainerFromIndex(1);
            Assert.InRange(second.TranslatePoint(new Point(), viewport).Y, -1, viewport.ViewportHeight - 1);
            window.Width = 720; await Idle();
            Assert.InRange(second.TranslatePoint(new Point(), viewport).Y, -1, 1);
            Assert.Equal(0, hardware.OpenCalls);
        }
        finally { window?.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window?.UpdateLayout(); }
    });

    [Theory][InlineData(0, 0)][InlineData(0, 1)][InlineData(0, 2)]
    [InlineData(1, 0)][InlineData(1, 1)][InlineData(2, 0)][InlineData(2, 2)]
    public Task ModalViewerScrollFollowsChannelAcrossResultAndLayoutChanges(int path, int kind) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        ModalComparisonWindow? window = null;
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(path, longLabels: true));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            if (path == 0 && kind == 1) await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 0 && kind == 2) await vm.FitRealModalAsync();
            else if (path == 1 && kind == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 2 && kind == 2) await vm.FitMatrixDynamicsAsync();
            Assert.False(vm.HasError, vm.ErrorMessage);
            Assert.True(path == 0 ? vm.PrepareCurrentDynamicsExport() : vm.PrepareCommonExport());
            vm.SelectedExportContentKind = path == 0 ? ExportContent.DynamicsComparison : ExportContent.CommonCurves;
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.ExportResultsAsync(files.Path("before.csv")), vm.ErrorMessage);
            var result = path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent;
            window = new(path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm))
            { Width = 720, Height = 540, Left = -10000, Top = -10000, WindowStyle = WindowStyle.None,
                WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
            window.Show(); await Idle();
            var viewport = (ScrollViewer)window.FindName("PlotViewport"); var cards = (ItemsControl)window.FindName("PlotCards");
            var index = Math.Min(1, window.Model.Cards.Count - 1);
            var target = (FrameworkElement)cards.ItemContainerGenerator.ContainerFromIndex(index);
            viewport.ScrollToVerticalOffset(target.TranslatePoint(new Point(), cards).Y + 25); await Idle();
            var fraction = -target.TranslatePoint(new Point(), viewport).Y / target.ActualHeight;
            Assert.InRange(fraction, .01, .5);
            window.Model.Cards[0].Primary.Axes[0].Zoom(26, 31);
            foreach (var form in window.Model.Presentations)
            {
                window.Model.Presentation = form; await Idle(); Check();
                window.Width = 1280; await Idle(); Check();
                window.Width = 720; await Idle(); Check();
            }
            viewport.ScrollToTop(); await Idle();
            window.Width = 1280; await Idle(); Assert.Equal(0, viewport.VerticalOffset);
            window.Width = 720; await Idle(); Assert.Equal(0, viewport.VerticalOffset);
            target = (FrameworkElement)cards.ItemContainerGenerator.ContainerFromIndex(index);
            viewport.ScrollToVerticalOffset(target.TranslatePoint(new Point(), cards).Y + fraction * target.ActualHeight); await Idle(); Check();
            window.Hide(); window.ShowForReview(); await Idle(); Check();
            Assert.Same(result, path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent); Assert.False(vm.IsDirty);
            window.Model.SelectedResultKey = "Original"; await Idle(); Check();
            window.Model.SelectedResultKey = ((SingleModalResultKind)kind).ToString(); await Idle(); Check();
            if (window.Model.CanCompareOriginal)
            {
                window.Model.CompareOriginal = !window.Model.CompareOriginal; await Idle(); Check();
                window.Model.CompareOriginal = !window.Model.CompareOriginal; await Idle(); Check();
            }
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage); await Idle(); Check();
            Assert.True(await vm.ExportResultsAsync(files.Path("after.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            if (kind > 0)
            {
                if (path != 0) vm.ClearCommonRefinementCommand.Execute(null);
                else if (kind == 1) vm.ClearSingleRefinementCommand.Execute(null);
                else vm.ClearRealModalCommand.Execute(null);
                await Idle(); Check();
            }
            vm.NewProject(); await Idle(); Assert.Equal(0, viewport.VerticalOffset); Assert.Empty(window.Model.Cards);
            Assert.Equal(0, hardware.OpenCalls);

            void Check()
            {
                var card = (FrameworkElement)cards.ItemContainerGenerator.ContainerFromIndex(index);
                var desired = card.TranslatePoint(new Point(), cards).Y + fraction * card.ActualHeight;
                Assert.InRange(Math.Abs(viewport.VerticalOffset - Math.Clamp(desired, 0, viewport.ScrollableHeight)), 0, 1);
                Assert.Equal(26, window.Model.Cards[index].Primary.Axes[0].ActualMinimum);
                Assert.Equal(31, window.Model.Cards[index].Primary.Axes[0].ActualMaximum);
            }
        }
        finally { window?.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window?.UpdateLayout(); }
    });
}
