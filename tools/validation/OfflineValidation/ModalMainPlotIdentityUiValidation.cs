using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using OxyPlot;
using OxyPlot.Legends;
using OxyPlot.Series;
using OxyPlot.Wpf;

internal static partial class Program
{
    private static async Task ValidateModalMainPlotIdentity(MainWindowViewModel vm, Window owner, int path, string output, List<string> images)
    {
        var single = path == 0;
        var prefix = single ? "single" : path == 1 ? "shared" : "matrix";
        vm.SelectedTab = single ? 2 : 7; if (!single) vm.CommonWorkflowStep = 2;
        await Idle();
        FrameworkElement view = single ? Descendants(owner).OfType<ModalAnalysisView>().Single() : Descendants(owner).OfType<SharedModalView>().Single();
        if (!single)
        {
            var panel = Descendants(view).OfType<CommonCurrentPanel>().Single();
            ((TabControl)panel.FindName("ResultTabs")).SelectedIndex = 1;
            await Idle();
            Descendants(panel).OfType<Expander>().Single(e => Equals(e.Header, "残差曲线")).IsExpanded = true;
        }
        await Idle();
        var selector = single ? Descendants(view).OfType<ComboBox>().Single(c => c.GetBindingExpression(ItemsControl.ItemsSourceProperty)?.ParentBinding.Path.Path == "SingleModalResults") :
            (ComboBox)Descendants(view).OfType<CommonCurrentPanel>().Single().FindName("ResultSelector");
        var overlay = single ? (CheckBox)view.FindName("RefinementComparisonToggle") : Descendants(view).OfType<CheckBox>().Single(c => Equals(c.Content, "叠加原重构"));
        var selected = selector.SelectedIndex;
        selector.SelectedIndex = 0; await Idle(); Check(1);
        selector.SelectedIndex = selected; await Idle();
        foreach (var compare in new[] { false, true })
        {
            overlay.IsChecked = compare; await Idle(); Check(compare ? 2 : 1);
            foreach (var width in new[] { 960, 760 })
            {
                owner.Width = width; owner.Height = width == 960 ? 700 : 600; await Idle();
                Descendants(view).OfType<PlotView>().Single(p => ReferenceEquals(p.Model, Residual())).BringIntoView(); await Idle();
                var shot = Path.Combine(output, $"{prefix}-main-plot-legend-{compare}-{width}.png");
                await RenderVersionWindow(owner, shot, width, width == 960 ? 700 : 600); images.Add(shot);
            }
        }
        PlotModel Fit() => single ? vm.AnalysisResultPlot! : vm.CommonFitPlot!;
        PlotModel Residual() => single ? vm.AnalysisResidualPlot! : vm.CommonResidualPlot!;
        void Check(int count)
        {
            var fit = Fit().Series.Cast<LineSeries>().Skip(1).ToArray();
            var residual = Residual().Series.Cast<LineSeries>().ToArray();
            Require(residual.Length == count && fit.Length == count, "Main plot result/overlay did not follow its controls");
            Require(Residual().Legends.Count == 1 && Residual().Legends.Single().LegendPosition == LegendPosition.TopRight, "Main residual legend differs from linked plots");
            for (var i = 0; i < count; i++)
                Require((fit[i].Title, fit[i].Color, fit[i].LineStyle, fit[i].StrokeThickness) == (residual[i].Title, residual[i].Color, residual[i].LineStyle, residual[i].StrokeThickness),
                    "Residual curve identity differs from the fitted curve");
        }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); owner.UpdateLayout(); }
    }
}
