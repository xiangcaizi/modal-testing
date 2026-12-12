using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateSharedRefinementUi()
    {
        var output = Path.GetFullPath("artifacts/validation/shared-refinement-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var oldLevel = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize };
        var root = (FrameworkElement)window.Content; var images = new List<string>();
        try
        {
            window.Show(); var items = NoisySharedFixture.Create(); var path = Path.Combine(output, "refined.mtproj");
            await new ProjectStore().SaveFileAsync(path, new(items, items[0].Definition.Id));
            Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); vm.UseSharedAdvanced = true; vm.SharedReferenceConfirmed = true; vm.SharedHighOrder = "20";
            await vm.ScanSharedAdvancedAsync(); vm.SuggestSharedAdvancedCommand.Execute(null); await vm.ReconstructSharedAdvancedAsync();
            Require(vm.AdvancedSharedModal?.Scan.Selected.Count == 4, vm.ErrorMessage);
            vm.SharedNoiseAssumptionsConfirmed = true; await vm.RefineSharedAsync(SharedRefinementWeighting.H1OutputNoise);
            Require(vm.AdvancedSharedModal?.Refinement is not null, vm.ErrorMessage);
            vm.SelectedTab = 7; await Render("initial", 1200, 820);
            var view = Descendants(root).OfType<AdvancedSharedPanel>().Single(); var panel = (Expander)view.FindName("RefinementPanel"); panel.IsExpanded = true;
            var checkedKeys=vm.SharedAdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key).ToArray();
            Require(vm.FilteredSharedAdvancedRows.Count<vm.SharedAdvancedRows.Count,"Chains did not collapse");
            await Render("chains-small",760,600,(FrameworkElement)view.FindName("Candidates"));
            vm.SharedCandidateAllOrders=true;await Render("all-orders-wide",1200,820,(FrameworkElement)view.FindName("Candidates"));vm.SharedCandidateAllOrders=false;
            Require(checkedKeys.SequenceEqual(vm.SharedAdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key)),"Chain view changed selection");
            await Render("refinement-wide", 1200, 820, panel); await Render("refinement-small", 760, 600, panel);
            var quality=(Expander)view.FindName("RefinementQuality");quality.IsExpanded=true;
            vm.RefinementReviewPole=vm.RefinementReviewPoles.First(p=>p.Evidence.BeforeHz is >140 and <150);vm.RefinementReviewChannel=vm.RefinementReviewChannels[1];
            Require(vm.RefinementReviewChannel.Evidence.AfterResidualToNoise<1.5,"Unexpected refinement review");
            await Render("quality-wide",1200,820,(FrameworkElement)view.FindName("RefinementReviewTable"));
            await Render("quality-small",760,600,(FrameworkElement)view.FindName("RefinementReviewTable"));
            await Render("local-review-small",760,600,(FrameworkElement)view.FindName("RefinementReviewPlotView"));
            var reviewView=(OxyPlot.Wpf.PlotView)view.FindName("RefinementReviewPlotView");
            foreach(var width in new[]{1200,760})
            {
                await Render($"review-layout-{width}",width,width==760?600:820,reviewView);
                Require(reviewView.IsVisible,"Shared refinement review is not visible");
                for(var i=0;i<reviewView.Model.Series.Count;i++)
                {
                    await ShowDiagnosticTracker(window,reviewView,i);
                    await Render($"review-tracker-{width}-{i}",width,width==760?600:820,reviewView);
                    ((OxyPlot.IPlotView)reviewView).HideTracker();
                }
            }
            var current=Descendants(root).OfType<CommonCurrentPanel>().Single(); ((System.Windows.Controls.TabControl)current.FindName("ResultTabs")).SelectedIndex=1; vm.CommonCurve="相位"; await Render("refined-phase-small",760,600,(FrameworkElement)current.FindName("FitPlot"));
            vm.AnalysisVersionName = "噪声加权精修"; Require(vm.SaveAnalysisVersion(), vm.ErrorMessage);
            Require(await vm.SaveProjectAsync(path), vm.ErrorMessage); Require(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            Require(vm.AdvancedSharedModal?.Refinement is not null && vm.AnalysisVersions[0].Snapshot.AdvancedSharedModal?.Refinement is not null, "Refinement did not reopen");
            Require(vm.RefinementReviewPoles.Count==4 && vm.AnalysisVersions[0].Snapshot.AdvancedSharedModal!.Refinement!.Review.Poles.Count==4,"Review did not reopen");
            Require(hardware.Calls == 0, "Hardware used"); Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { HardwareCalls = hardware.Calls, BindingErrors = errors.Messages, Reopened = true, NamedVersionReopened = true, Screenshots = images }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Shared refinement UI validation passed: " + output);
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = oldLevel; }
        async Task Render(string name, int width, int height, FrameworkElement? target = null)
        {
            vm.CommonWorkflowStep=target?.Name=="Candidates"?1:2;
            window.Width = width; window.Height = height; root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); target?.BringIntoView(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); var image = Path.Combine(output, name + ".png");
            using var stream = File.Create(image); encoder.Save(stream); images.Add(image);
        }
    }
}
