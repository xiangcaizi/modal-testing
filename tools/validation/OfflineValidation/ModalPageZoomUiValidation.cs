using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;
using OxyPlot;
using OxyPlot.Wpf;

internal static partial class Program
{
    private static async Task ValidateModalPageZoom(MainWindowViewModel vm, Window owner, FrameworkElement view, int path, string output, List<string> images)
    {
        var single = path is 0 or 4;
        var prefix = path switch { 0 => "single", 1 => "shared", 2 => "matrix", 3 => "local-common", _ => "local-single" };
        var binding = single ? "AnalysisCurve" : path == 3 ? "SharedLocalCurve" : "CommonCurve";
        var selector = Descendants(view).OfType<ComboBox>().Single(c => c.GetBindingExpression(ComboBox.SelectedItemProperty)?.ParentBinding.Path.Path == binding);
        var resetCommand = single ? vm.ResetAnalysisZoomCommand : path == 3 ? vm.ResetSharedLocalZoomCommand : vm.ResetCommonZoomCommand;
        var reset = Descendants(view).OfType<Button>().Single(b => ReferenceEquals(b.Command, resetCommand));
        await Form("幅值");
        Fit().Axes[1].Zoom(-.00001, .0001); Residual().Axes[1].Zoom(0, .0002);
        await Form("相位"); Fit().Axes[1].Zoom(-45, 90);
        await Form("幅值"); Check(-.00001, .0001);
        await Shot("magnitude", 960, 700);
        await Form("相位"); Check(-45, 90);
        if (!single)
        {
            var channelBinding = path == 3 ? "SelectedSharedPoint" : "CommonChannelId";
            var channel = Descendants(view).OfType<ComboBox>().Single(c => c.GetBindingExpression(path == 3 ? ComboBox.SelectedItemProperty : ComboBox.SelectedValueProperty)?.ParentBinding.Path.Path == channelBinding);
            channel.SelectedIndex = 1; await Idle(); Fit().Axes[1].Zoom(-80, 120);
            channel.SelectedIndex = 0; await Idle(); Check(-45, 90);
        }
        await Shot("phase", 760, 600);
        ((IInvokeProvider)new ButtonAutomationPeer(reset).GetPattern(PatternInterface.Invoke)!).Invoke(); await Idle();
        foreach (var form in new[] { "幅值", "相位" })
        {
            await Form(form);
            foreach (var plot in new[] { Fit(), Residual() })
            {
                ((IPlotModel)plot).Update(true);
                var range = (plot.Axes[1].ActualMinimum, plot.Axes[1].ActualMaximum);
                plot.Axes[1].Reset(); ((IPlotModel)plot).Update(true);
                Require(range == (plot.Axes[1].ActualMinimum, plot.Axes[1].ActualMaximum), "Page reset retained a hidden vertical range");
            }
        }
        var cancelledInput = Path.Combine(output, prefix + "-cancel.frf");
        await File.WriteAllTextAsync(cancelledInput, "100 1 2\n200 3 4");
        var checkedBusy = false;
        await vm.ImportAsync(cancelledInput, _ =>
        {
            var frame = new DispatcherFrame(); Exception? failure = null;
            owner.Dispatcher.BeginInvoke(new Action(async () =>
            {
                try
                {
                    Require(vm.IsBusy, "Busy viewing check did not enter a pending operation");
                    await Form("相位");
                    Fit().Axes[0].Zoom(26, 31); Fit().Axes[1].Zoom(-45, 90);
                    Residual().Axes[1].Zoom(0, .0002);
                    Require(reset.IsEnabled && resetCommand.CanExecute(null), "Page zoom reset is disabled while viewing remains available");
                    await Shot("busy-wide", 1200, 820); await Shot("busy-compact", 760, 600);
                    ((IInvokeProvider)new ButtonAutomationPeer(reset).GetPattern(PatternInterface.Invoke)!).Invoke(); await Idle();
                    foreach (var plot in new[] { Fit(), Residual() })
                    {
                        ((IPlotModel)plot).Update(true);
                        var restored = (plot.Axes[0].ActualMinimum, plot.Axes[0].ActualMaximum,
                            plot.Axes[1].ActualMinimum, plot.Axes[1].ActualMaximum);
                        plot.ResetAllAxes(); ((IPlotModel)plot).Update(true);
                        Require(restored == (plot.Axes[0].ActualMinimum, plot.Axes[0].ActualMaximum,
                            plot.Axes[1].ActualMinimum, plot.Axes[1].ActualMaximum), "Busy reset did not restore automatic axes");
                    }
                    checkedBusy = true;
                }
                catch (Exception e) { failure = e; }
                finally { frame.Continue = false; }
            }));
            Dispatcher.PushFrame(frame);
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            return null;
        });
        Require(checkedBusy && !vm.IsBusy && reset.IsEnabled, "Cancelled operation did not restore normal viewing state");
        PlotModel Fit() => single ? vm.AnalysisResultPlot! : path == 3 ? vm.SharedFitPlot! : vm.CommonFitPlot!;
        PlotModel Residual() => single ? vm.AnalysisResidualPlot! : path == 3 ? vm.SharedResidualPlot! : vm.CommonResidualPlot!;
        async Task Form(string form) { selector.SelectedItem = single ? vm.Curves.Single(c => c.Label == form) : form; await Idle(); }
        void Check(double low, double high)
        {
            ((IPlotModel)Fit()).Update(true); ((IPlotModel)Residual()).Update(true);
            Require(Fit().Axes[1].ActualMinimum == low && Fit().Axes[1].ActualMaximum == high, "Page lost the selected curve's vertical range");
            Require(Residual().Axes[1].ActualMinimum == 0 && Residual().Axes[1].ActualMaximum == .0002, "Residual amplitude range followed the curve-form selector");
        }
        async Task Shot(string form, int width, int height)
        {
            owner.Width = width; owner.Height = height; await Idle();
            FrameworkElement target = form.StartsWith("busy", StringComparison.Ordinal) ? reset :
                Descendants(view).OfType<PlotView>().Single(p => ReferenceEquals(p.Model, Fit()));
            target.BringIntoView(); await Idle();
            var image = Path.Combine(output, $"{prefix}-page-zoom-{form}.png");
            await RenderVersionWindow(owner, image, width, height); images.Add(image);
        }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); owner.UpdateLayout(); }
    }
}
