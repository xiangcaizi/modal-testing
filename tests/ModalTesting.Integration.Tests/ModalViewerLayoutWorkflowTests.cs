using System.Windows;
using System.IO;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.Storage.Exports;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0, 0)][InlineData(0, 1)][InlineData(0, 2)]
    [InlineData(1, 0)][InlineData(1, 1)][InlineData(2, 0)][InlineData(2, 2)]
    [InlineData(0, 2, true)][InlineData(1, 1, true)][InlineData(2, 2, true)]
    public Task ModalViewerFitsPlotsToItsActualViewport(int path, int kind, bool longLabels = false) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        ModalComparisonWindow? window = null;
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(path, longLabels));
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
            { Width = 1280, Height = 1100, Left = -10000, Top = -10000, WindowStyle = WindowStyle.None,
                WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
            window.Show(); await Idle();
            var cards = (ItemsControl)window.FindName("PlotCards");
            var viewport = (ScrollViewer)window.FindName("PlotViewport");
            Check(fill: true);
            window.Model.SelectedMode = window.Model.Modes.Last(); var key = window.Model.SelectedModeKey;
            window.Model.Cards[0].Primary.Axes[0].Zoom(26, 31);
            foreach (var form in window.Model.Presentations)
            {
                window.Model.Presentation = form; await Idle(); Check(fill: true);
                foreach (var (width, height) in new[] { (720, 540), (720, 800), (1280, 1100) })
                {
                    window.Width = width; window.Height = height; await Idle(); viewport.ScrollToTop(); await Idle();
                    Assert.Equal(width >= 1000 && path != 0 ? 2 : 1, window.PlotColumns);
                    Check(fill: width == 1280 || path == 0 && height == 800);
                    foreach (var plot in window.Model.Cards.SelectMany(c => c.Phase is null ? new[] { c.Primary } : new[] { c.Primary, c.Phase }))
                    {
                        Assert.Equal(26, plot.Axes[0].ActualMinimum, 8); Assert.Equal(31, plot.Axes[0].ActualMaximum, 8);
                    }
                }
            }
            Assert.Equal(key, window.Model.SelectedModeKey);
            Assert.Same(result, path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent); Assert.False(vm.IsDirty);
            Assert.True(await vm.ExportResultsAsync(files.Path("after.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage); await Idle(); Check(fill: true);
            window.Model.Presentation = "幅值 + 相位"; await Idle(); Check(fill: true);
            if (kind > 0)
            {
                window.Model.SelectedResultKey = "Original"; await Idle(); Check(fill: true);
                if (path != 0) vm.ClearCommonRefinementCommand.Execute(null);
                else if (kind == 1) vm.ClearSingleRefinementCommand.Execute(null);
                else vm.ClearRealModalCommand.Execute(null);
                await Idle(); Check(fill: true);
            }
            vm.NewProject(); await Idle(); Assert.Empty(window.Model.Cards);
            Assert.Equal(0, hardware.OpenCalls);

            void Check(bool fill)
            {
                var plots = ViewerChildren(cards).OfType<OxyPlot.Wpf.PlotView>().Where(p => p.IsVisible).ToArray();
                Assert.Equal(window.Model.Cards.Count * (window.Model.Presentation == "幅值 + 相位" ? 2 : 1), plots.Length);
                Assert.All(plots, p => Assert.True(p.ActualHeight >= (window.Model.Presentation == "幅值 + 相位" ? 125 : 250), "Plot became too short"));
                if (fill)
                {
                    Assert.InRange(viewport.ScrollableHeight, 0, 1);
                    var bottom = plots.Max(p => p.TranslatePoint(new Point(0, p.ActualHeight), viewport).Y);
                    Assert.InRange(viewport.ViewportHeight - bottom, 18, 28);
                }
                else
                {
                    viewport.ScrollToBottom(); window.UpdateLayout();
                    var bottom = plots.Last().TranslatePoint(new Point(0, plots.Last().ActualHeight), viewport).Y;
                    Assert.InRange(bottom, 0, viewport.ViewportHeight);
                }
            }
        }
        finally { window?.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window?.UpdateLayout(); }
    });

    private static IEnumerable<DependencyObject> ViewerChildren(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i); yield return child;
            foreach (var nested in ViewerChildren(child)) yield return nested;
        }
    }
}
