using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Series;

internal static partial class Program
{
    private static async Task ValidateModalPlots(MainWindowViewModel vm, Window window, int path, string output, List<string> images)
    {
        var prefix = path == 0 ? "single" : path == 1 ? "shared" : "matrix";
        var project = Path.Combine(output, prefix + "-phase-gap.mtproj");
        await new ProjectStore().SaveFileAsync(project, ModalPlotFixture.Create(path));
        Require(await vm.OpenProjectAsync(project), vm.ErrorMessage); vm.SelectedTab = path == 0 ? 2 : 7;
        if (path != 0) vm.CommonWorkflowStep = 2;
        window.Width = 960; window.Height = 700;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        FrameworkElement panel = path == 0 ? Descendants(window).OfType<ModalAnalysisView>().Single() : Descendants(window).OfType<CommonCurrentPanel>().Single();
        if (path != 0) ((TabControl)panel.FindName("ResultTabs")).SelectedIndex = 1;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        var selector = Descendants(panel).OfType<ComboBox>().Single(c => c.GetBindingExpression(ComboBox.SelectedItemProperty)?.ParentBinding.Path.Path == (path == 0 ? "AnalysisCurve" : "CommonCurve"));
        selector.SelectedItem = path == 0 ? vm.Curves.Single(c => c.Kind == CurveKind.Phase) : "相位";
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        var main = path == 0 ? vm.AnalysisResultPlot! : vm.CommonFitPlot!;
        var residual = path == 0 ? vm.AnalysisResidualPlot! : vm.CommonResidualPlot!;
        CheckGap(main);
        Require(await vm.SaveProjectAsync(project), vm.ErrorMessage);
        var result = path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent;
        var command = path == 0 ? vm.ResetAnalysisZoomCommand : vm.ResetCommonZoomCommand;
        var button = Descendants(panel).OfType<Button>().Single(b => ReferenceEquals(b.Command, command));
        await Reset([main, residual], button);
        Require(ReferenceEquals(result, path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent) && !vm.IsDirty,
            "Reset changed the saved current result");
        window.Width = 760; window.Height = 600; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        button.BringIntoView(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        var position = button.TranslatePoint(new Point(), window);
        Require(button.IsVisible && button.IsEnabled && position.X >= 0 && position.X + button.ActualWidth <= window.ActualWidth &&
            position.Y >= 0 && position.Y + button.ActualHeight <= window.ActualHeight, "Reset action outside compact window");
        var shot = Path.Combine(output, prefix + "-plot-reset-760.png"); await RenderVersionWindow(window, shot, 760, 600); images.Add(shot);

        var viewer = new ModalComparisonWindow(path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm)) { Owner = window };
        PrepareOffscreen(viewer); viewer.Show();
        try
        {
            var forms = Descendants(viewer).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "联动曲线形式");
            forms.SelectedItem = "相位"; forms.SelectedItem = "幅值 + 相位";
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); viewer.UpdateLayout();
            foreach (var card in viewer.Model.Cards) CheckGap(card.Phase!);
            var plots = viewer.Model.Cards.SelectMany(c => new[] { c.Primary, c.Phase! }).ToArray();
            await Reset(plots, Descendants(viewer).OfType<Button>().Single(b => ReferenceEquals(b.Command, viewer.Model.ResetCommand)));
            var samples = viewer.Model.Cards[0].Channel.Input;
            plots[0].Axes[0].Zoom(samples[240].FrequencyHz, samples[285].FrequencyHz);
            foreach (var p in plots) p.InvalidatePlot(false);
            shot = Path.Combine(output, prefix + "-phase-gap-linked.png"); await RenderVersionWindow(viewer, shot, 1200, 820); images.Add(shot);
            await ValidateModalTracker(viewer, prefix, output, images);
        }
        finally { viewer.Close(); }

        static void CheckGap(PlotModel plot)
        {
            var points = ((LineSeries)plot.Series[0]).Points;
            Require(points.Skip(250).Take(21).All(p => double.IsNaN(p.Y)), "Undefined phase rendered as zero");
            Require(double.IsFinite(points[271].Y), "Tiny nonzero phase removed");
        }
        static async Task Reset(PlotModel[] plots, Button reset)
        {
            foreach (var p in plots) ((IPlotModel)p).Update(true);
            var axes = plots.SelectMany(p => p.Axes).ToArray();
            var ranges = axes.Select(a => (a.ActualMinimum, a.ActualMaximum)).ToArray();
            plots[0].Axes[0].Zoom(ranges[0].ActualMinimum + 5, ranges[0].ActualMaximum - 5);
            foreach (var p in plots) p.Axes[1].Zoom(-10, 10);
            Require(reset.IsEnabled, "Reset unavailable");
            ((IInvokeProvider)new ButtonAutomationPeer(reset).GetPattern(PatternInterface.Invoke)).Invoke();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            foreach (var p in plots) ((IPlotModel)p).Update(true);
            for (var i = 0; i < axes.Length; i++) Require(axes[i].ActualMinimum == ranges[i].ActualMinimum && axes[i].ActualMaximum == ranges[i].ActualMaximum,
                "Reset did not restore frequency and independent vertical axes");
        }
    }
}
