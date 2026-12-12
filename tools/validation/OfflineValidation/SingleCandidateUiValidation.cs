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
    private static async Task ValidateSingleCandidatesUi()
    {
        var output=Path.GetFullPath("artifacts/validation/single-candidates-ui/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(output);
        var errors=new BindingErrors();var oldLevel=PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Switch.Level=SourceLevels.Error;PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        var hardware=new UnifiedNoHardware();var vm=new MainWindowViewModel(hardware);var window=new MainWindow(vm){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-32000,Top=-32000,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize};
        var root=(FrameworkElement)window.Content;var images=new List<string>();
        try
        {
            window.Show();var m=NoisySharedFixture.Create(.001)[1];var project=Path.Combine(output,"single.mtproj");await new ProjectStore().SaveFileAsync(project,new([m],m.Definition.Id));
            Require(await vm.OpenProjectAsync(project),vm.ErrorMessage);vm.AnalysisMethod=vm.AnalysisMethods.Single(m=>m.Kind==AnalysisFitKind.Advanced);vm.AdvancedHighOrder="20";
            await vm.RunAnalysisAsync();Require(vm.AdvancedModal?.CandidateReview is not null,vm.ErrorMessage);
            vm.SuggestAdvancedCommand.Execute(null);Require(vm.AdvancedRows.Count(r=>r.Included)==4,"Strict selection regression");
            await Render("overview",1200,820);
            var plotView = (OxyPlot.Wpf.PlotView)Descendants(root).OfType<ModalAnalysisView>().Single().FindName("StabilityPlot");
            var pole = vm.AdvancedRows.First(r => r.Included).Pole;
            var px = plotView.Model.Axes.First(a => a.Position == OxyPlot.Axes.AxisPosition.Bottom).Transform(pole.FrequencyHz);
            var py = plotView.Model.Axes.First(a => a.Position == OxyPlot.Axes.AxisPosition.Left).Transform(pole.Order);
            var hit = typeof(ModalAnalysisView).Assembly.GetType("ModalTesting.Desktop.Views.PolePlotInteraction")!.GetMethod("Hit",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic,
                [typeof(OxyPlot.Wpf.PlotView), typeof(Point), typeof(IEnumerable<AdvancedPoleRow>)])!;
            var key = (string?)hit.Invoke(null, [plotView, new Point(px, py), vm.AdvancedRows]);
            Require(key == pole.Key, "Rendered stabilization point cannot be selected");
            vm.ToggleSinglePole(key!); Require(!vm.AdvancedRows.Single(r => r.Pole.Key == key).Included, "Graph did not deselect pole");
            vm.ToggleSinglePole(key!); Require(vm.AdvancedRows.Single(r => r.Pole.Key == key).Included, "Graph did not reselect pole");
            var view=Descendants(root).OfType<ModalAnalysisView>().Single();var list=(FrameworkElement)view.FindName("SingleCandidateList"); ((Expander)view.FindName("CandidateListPanel")).IsExpanded=true;
            await Render("candidates-wide",1200,820,list);await Render("candidates-compact",900,680,list);await Render("candidates-small",760,600,list);
            var grid=(DataGrid)view.FindName("AdvancedPoles");var gridScroll=Descendants(grid).OfType<ScrollViewer>().First();Require(gridScroll.ScrollableWidth<1,"Candidate numeric columns require horizontal scrolling");
            var decision = (FrameworkElement)view.FindName("CandidateDecisionCard");
            vm.AdvancedCandidate = vm.AdvancedRows.First(r => r.Included);
            foreach (var (width, height, name) in new[] { (1200, 820, "wide"), (900, 680, "compact"), (760, 600, "small") })
                await Render("decision-" + name, width, height, decision);
            ((Expander)view.FindName("CandidateChecksPanel")).IsExpanded=true;
            var nextAction = (Button)view.FindName("CandidateNextAction");
            await Render("decision-action-small", 760, 600, nextAction);
            var decisionScroll = (ScrollViewer)view.FindName("ResultsScroll");
            var actionY = nextAction.TransformToAncestor(decisionScroll).Transform(new Point()).Y;
            Require(nextAction.IsEnabled && actionY >= -1 && actionY + nextAction.ActualHeight <= decisionScroll.ViewportHeight + 1, "Small-window next action unreachable");
            Require(vm.SingleCandidateOverview.Contains(CandidatePolicyNames.Overall), "Applied policy not shown beside candidate");
            Require(vm.SingleCandidateSelectionState.Contains("已勾选") && vm.SingleCandidateSelectionState.Contains("尚无结果"), "Selection confused with reconstruction");
            var originalScan = vm.AdvancedModal; var originalKeys = vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToArray();
            await ValidatePolicyAuditWindow(vm.AdvancedModal!, vm.AdvancedCandidate!.Pole.Key, output);
            Require(ReferenceEquals(originalScan, vm.AdvancedModal) && originalKeys.SequenceEqual(vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key)), "Comparison changed main result or selection");
            await Render("candidate-table-small",760,600,grid);
            var manual=vm.FilteredSingleCandidateRows.First(r=>!r.Included);
            grid.SelectedItem=manual;grid.CurrentCell=new DataGridCellInfo(manual,grid.Columns[0]);grid.ScrollIntoView(manual);grid.UpdateLayout();
            Require(grid.BeginEdit(),"Could not edit candidate checkbox");grid.UpdateLayout();
            var cellContent=grid.Columns[0].GetCellContent(manual);
            var checkbox=cellContent as CheckBox ?? Descendants(cellContent).OfType<CheckBox>().Single();checkbox.SetCurrentValue(CheckBox.IsCheckedProperty,true);
            checkbox.GetBindingExpression(CheckBox.IsCheckedProperty)!.UpdateSource();grid.CommitEdit(DataGridEditingUnit.Row,true);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);Require(manual.Included && vm.FilteredSingleCandidateRows.Contains(manual),"Checkbox edit lost selected candidate");manual.Included=false;
            var checkedKeys=vm.AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key).ToArray();vm.SingleCandidateFilter="不推荐";
            Require(checkedKeys.All(k=>vm.FilteredSingleCandidateRows.Any(r=>r.Pole.Key==k)),"Filter hid manual selection");await Render("filtered-small",760,600,list);
            var hidden=vm.AdvancedRows.First(r=>!vm.FilteredSingleCandidateRows.Contains(r));vm.SelectPole(hidden.Pole.Key,false);
            Require(vm.SingleCandidateAllOrders && vm.SingleCandidateFilter=="全部","Plot selection did not reveal candidate");await Render("all-orders",900,680,list);
            vm.SingleCandidateAllOrders=false;vm.AdvancedCandidate=vm.AdvancedRows.First(r=>r.Included);
            ((Button)view.FindName("SingleCandidateEvidenceNavigation")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Render("evidence-wide",1200,820);
            ((Button)view.FindName("ToggleAnalysisSettings")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Render("local-small",760,600,(FrameworkElement)view.FindName("SingleCandidatePlotView"));
            vm.CandidateCurve = vm.Curves.Single(c => c.Kind == CurveKind.Phase);
            await Render("local-phase-small",760,600,(FrameworkElement)view.FindName("SingleCandidatePlotView"));
            ((Expander)view.FindName("CandidateNoisePanel")).IsExpanded=true;
            await Render("noise-small",760,600,(FrameworkElement)view.FindName("CandidateNoisePlot"));
            vm.SingleCandidateNoiseConfirmed=true;Require(vm.SingleCandidatePolicyPending,"Policy draft missing");await Render("pending-policy",900,680,(FrameworkElement)view.FindName("AdvancedPanel"));
            await Render("decision-pending",900,680,decision);
            await vm.ReviewSingleCandidatesAsync();Require(!vm.HasError,vm.ErrorMessage);
            ((Expander)view.FindName("IdentificationDetails")).IsExpanded=true;
            var diagnostics=(Expander)view.FindName("SingleDiagnosticsSection");diagnostics.IsExpanded=true;
            var diagnosticGrid=(DataGrid)view.FindName("SingleDiagnosticsGrid");diagnosticGrid.SelectedItem=vm.SingleDiagnosticRows.First(r=>r.Frontier);
            Require(vm.ContinueSingleScanCommand.CanExecute(null),"Eligible boundary continuation disabled");
            await Render("diagnostics-wide",1200,820,diagnostics);await Render("diagnostics-small",760,600,diagnostics);diagnostics.IsExpanded=false;
            await vm.ReconstructAdvancedAsync();Require(vm.HasAdvancedReconstruction,vm.ErrorMessage);
            Require(await vm.SaveProjectAsync(project),vm.ErrorMessage);var snapshot=JsonSerializer.Serialize(vm.AdvancedModal!.CandidateReview!.Evidence);
            Require(await vm.OpenProjectAsync(project),vm.ErrorMessage);Require(snapshot==JsonSerializer.Serialize(vm.AdvancedModal!.CandidateReview!.Evidence) && vm.SingleCandidateNoiseConfirmed,"Review did not reopen");
            Require(hardware.Calls==0 && errors.Messages.Count==0,string.Join("\n",errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new {HardwareCalls=hardware.Calls,BindingErrors=errors.Messages,Reopened=true,
                Candidates=vm.AdvancedRows.Count,Chains=vm.AdvancedRows.Select(r=>r.ChainKey).Distinct().Count(),VisibleRows=vm.FilteredSingleCandidateRows.Count,NumericColumnsScrollableWidth=gridScroll.ScrollableWidth,SmallWindowActionReachable=true,DecisionStatesSeparate=true,Screenshots=images},new JsonSerializerOptions{WriteIndented=true}));
            Console.WriteLine("Single candidates UI validation: "+output);
        }
        finally{window.DataContext=null;vm.DisposeSignals();window.Close();PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);PresentationTraceSources.DataBindingSource.Switch.Level=oldLevel;}
        async Task Render(string name,int width,int height,FrameworkElement? target=null)
        {
            var beforeKeys = vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToArray();
            window.Width=width;window.Height=height;root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);root.UpdateLayout();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);root.UpdateLayout();
            if(target is not null)
            {
                var view=Descendants(root).OfType<ModalAnalysisView>().Single();var scroll=(ScrollViewer)view.FindName("ResultsScroll");
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset+target.TransformToAncestor(scroll).Transform(new Point()).Y);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);root.UpdateLayout();
            }
            Require(beforeKeys.SequenceEqual(vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key)), "Rendering changed selection at " + name);
            var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(root);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var path=Path.Combine(output,name+".png");using var stream=File.Create(path);encoder.Save(stream);images.Add(path);
        }
    }
}
