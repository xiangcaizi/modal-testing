using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateModalViewerLayout(MainWindowViewModel vm, Window owner, int path, string output, List<string> images)
    {
        var prefix = path == 0 ? "single" : path == 1 ? "shared" : "matrix";
        var file = Path.Combine(output, prefix + "-viewer-layout.mtproj");
        await new ProjectStore().SaveFileAsync(file, ModalPlotFixture.Create(path, longLabels: true));
        Require(await vm.OpenProjectAsync(file), vm.ErrorMessage);
        if (path == 0) await vm.FitRealModalAsync();
        else if (path == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
        else await vm.FitMatrixDynamicsAsync();
        Require(!vm.HasError, vm.ErrorMessage);
        var viewer = new ModalComparisonWindow(path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm)) { Owner = owner };
        PrepareOffscreen(viewer); viewer.Show();
        try
        {
            var viewport = (ScrollViewer)viewer.FindName("PlotViewport");
            var forms = Descendants(viewer).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "联动曲线形式");
            var result = Descendants(viewer).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "联动窗口当前结果");
            await Render("pair-wide", 1280, 1100, fill: true);
            viewer.Model.Cards[0].Primary.Axes[0].Zoom(26, 31);
            viewer.Model.Cards[0].Primary.InvalidatePlot(false);
            await Render("pair-small-top", 720, 540, fill: false);
            await Render("pair-small-bottom", 720, 540, fill: false, bottom: true);
            await Render("pair-medium", 720, 800, fill: path == 0);
            forms.SelectedItem = "相位"; await Idle();
            await Render("phase-wide", 1280, 1100, fill: true);
            Require(Descendants(viewer).OfType<OxyPlot.Wpf.PlotView>().Count(p => p.IsVisible) == viewer.Model.Cards.Count, "Single-form view retained an empty plot row");
            forms.SelectedItem = "幅值 + 相位"; result.SelectedValue = "Original"; await Idle();
            await Render("original-wide", 1280, 1100, fill: true);
            foreach (var card in viewer.Model.Cards)
                foreach (var plot in new[] { card.Primary, card.Phase! })
                    Require(Math.Abs(plot.Axes[0].ActualMinimum - 26) < 1e-8 && Math.Abs(plot.Axes[0].ActualMaximum - 31) < 1e-8, "Layout changes reset the linked frequency range");

            async Task Render(string suffix, int width, int height, bool fill, bool bottom = false)
            {
                viewer.Width = width; viewer.Height = height; await Idle();
                if (bottom) viewport.ScrollToBottom(); else viewport.ScrollToTop();
                await Idle();
                var plots = Descendants(viewer).OfType<OxyPlot.Wpf.PlotView>().Where(p => p.IsVisible).ToArray();
                Require(plots.All(p => p.ActualHeight >= (viewer.Model.Presentation == "幅值 + 相位" ? 125 : 250)), "A chart lost its minimum readable size");
                var lastBottom = plots.Max(p => p.TranslatePoint(new Point(0, p.ActualHeight), viewport).Y);
                if (fill)
                    Require(viewport.ScrollableHeight <= 1 && viewport.ViewportHeight - lastBottom is >= 18 and <= 28,
                        "Plots leave unused vertical space or require unnecessary scrolling");
                if (bottom) Require(lastBottom <= viewport.ViewportHeight, "The final plot cannot be reached by scrolling");
                var shot = Path.Combine(output, prefix + "-viewer-layout-" + suffix + ".png");
                await RenderVersionWindow(viewer, shot, width, height); images.Add(shot);
            }
            async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); viewer.UpdateLayout(); }
        }
        finally { viewer.Close(); }
    }
}
