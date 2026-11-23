using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateSingleDuplicateUi()
    {
        var output=Path.GetFullPath("artifacts/validation/single-duplicates-ui/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(output);
        var errors=new BindingErrors();var old=PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Switch.Level=SourceLevels.Error;PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        var hardware=new UnifiedNoHardware();var vm=new MainWindowViewModel(hardware);SingleDuplicateReviewWindow? window=null;Window? host=null;
        var images=new List<string>();var geometries=new List<object>();
        try
        {
            var sample=DuplicateReviewFixture.Measurement(DuplicateReviewFixture.Create(committedBoth:false,refined:true));var path=Path.Combine(output,"controlled.mtproj");
            await new ProjectStore().SaveFileAsync(path,new([sample],sample.Definition.Id));Require(await vm.OpenProjectAsync(path),vm.ErrorMessage);
            vm.AnalysisMethod=vm.AnalysisMethods.Single(a=>a.Kind==AnalysisFitKind.Advanced);
            foreach(var row in vm.AdvancedRows)row.Included=DuplicateReviewFixture.DraftKeys.Contains(row.Pole.Key);
            var committed=vm.AdvancedModal!;Require(committed.RefinementAdopted,"Fixture refinement must be adopted.");
            var view=new ModalAnalysisView{DataContext=vm};host=new Window{Content=view,Width=1060,Height=780};PrepareOffscreen(host);host.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            bool opened=false;
            // Exercise the actual navigation click inside an isolated offscreen parent.
            _ = host.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>
            {
                var child=Application.Current.Windows.OfType<SingleDuplicateReviewWindow>().Single();opened=child.DataContext is SingleDuplicateReviewModel;child.Close();
            }));
            ((Button)view.FindName("DuplicateReviewButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(opened,"Review entry did not open dialog.");host.Close();host=null;
            window=new(vm);PrepareOffscreen(window);window.Show();var model=(SingleDuplicateReviewModel)window.DataContext;
            var compute=(Button)window.FindName("ComputePreview");await Invoke(compute);
            for(var i=0;i<500&&(model.IsComputing||model.Preview is null);i++)await Task.Delay(10);
            Require(model.Preview is not null&&model.Rows.Count==3,"Comparison did not complete via bound button.");
            Require(ReferenceEquals(committed,vm.AdvancedModal)&&!((Button)window.FindName("ApplyDraft")).IsEnabled,"Preview modified result or default plan.");
            foreach(var (width,height,name) in new[]{(1060,780,"wide"),(900,680,"compact"),(760,600,"small")})
            {
                ((TabControl)window.FindName("ReviewTabs")).SelectedIndex=0;
                await Render("amplitude-"+name,width,height);
                var plot=(FrameworkElement)window.FindName("AmplitudePlot");Require(plot.ActualWidth>550&&plot.ActualHeight>170,"Comparison plot unusable.");
                foreach(var control in new[]{"ChoiceSelector","ApplyDraft","RestoreDraft","CloseReview"})
                {
                    var element=(FrameworkElement)window.FindName(control);var box=element.TransformToAncestor(window).TransformBounds(new Rect(element.RenderSize));
                    Require(box.Top>=0&&box.Bottom<=window.ActualHeight&&box.Left>=0&&box.Right<=window.ActualWidth,"Footer action clipped: "+control);
                }
                geometries.Add(new{width,height,PlotWidth=plot.ActualWidth,PlotHeight=plot.ActualHeight});
                ((TabControl)window.FindName("ReviewTabs")).SelectedIndex=1;await Render("residual-"+name,width,height);
            }
            ((TabControl)window.FindName("ReviewTabs")).SelectedIndex=2;await Render("evidence-small",760,600);
            await Invoke((Button)window.FindName("SaveBeforeVersion"));Require(vm.AnalysisVersions.Count==1&&vm.AnalysisVersions[0].Single!.RefinementAdopted,"Version did not retain original adoption.");
            ((TabControl)window.FindName("ReviewTabs")).SelectedIndex=0;
            ((ComboBox)window.FindName("ChoiceSelector")).SelectedItem=model.Choices.Single(c=>c.Choice==DuplicateChoice.OnlyA);
            await Invoke((Button)window.FindName("ApplyDraft"));Require(model.HasApplied&&ReferenceEquals(committed,vm.AdvancedModal),"Apply must only change draft.");
            await Render("applied-small",760,600);await Invoke((Button)window.FindName("RestoreDraft"));Require(!model.HasApplied,"Restore draft failed.");
            await Invoke((Button)window.FindName("ApplyDraft"));window.Close();window=null;
            await vm.ReconstructAdvancedAsync();Require(!vm.HasError,vm.ErrorMessage);Require(await vm.SaveProjectAsync(path)&&await vm.OpenProjectAsync(path),vm.ErrorMessage);
            Require(vm.AdvancedModal!.Selected.Select(p=>p.PoleKey).ToHashSet().SetEquals(["12:0","24:1"]),"Committed subset did not reopen.");
            Require(vm.AnalysisVersions.Single().Single!.RefinementAdopted,"Original saved version lost adoption.");
            window=new(vm);PrepareOffscreen(window);window.Show();Require(((SingleDuplicateReviewModel)window.DataContext).Pairs.Count==0,"Unexpected empty-case pair.");await Render("empty-small",760,600);window.Close();window=null;
            foreach(var row in vm.AdvancedRows)row.Included=DuplicateReviewFixture.DraftKeys.Contains(row.Pole.Key);
            window=new(vm);PrepareOffscreen(window);window.Show();model=(SingleDuplicateReviewModel)window.DataContext;await model.ComputeAsync();
            vm.AnalysisMinimum="25";await Render("invalidated-small",760,600);Require(!model.IsCurrent&&!((Button)window.FindName("ApplyDraft")).IsEnabled,"Stale plan remained applicable.");
            window.Close();window=null;Require(errors.Messages.Count==0&&hardware.Calls==0,string.Join("\n",errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new{HardwareCalls=hardware.Calls,BindingErrors=errors.Messages,
                EntryClick=true,ThreeVariants=true,DraftOnly=true,Restore=true,AdoptedRefinementPreserved=true,VersionReopened=true,CommittedSubsetReopened=true,StaleRejected=true,EmptyHandled=true,Geometry=geometries,Screenshots=images},new JsonSerializerOptions{WriteIndented=true}));
            Console.WriteLine("Single duplicate UI validation: "+output);
        }
        finally{window?.Close();host?.Close();vm.DisposeSignals();PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);PresentationTraceSources.DataBindingSource.Switch.Level=old;}
        async Task Render(string name,int width,int height){var file=Path.Combine(output,name+".png");await RenderVersionWindow(window!,file,width,height);images.Add(file);}
        static async Task Invoke(Button button)
        {
            Require(button.IsEnabled,"Bound button unexpectedly disabled: "+button.Name);
            ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
    }
}
