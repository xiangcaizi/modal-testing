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
    private static async Task ValidateSharedCandidateReviewUi()
    {
        var output=Path.GetFullPath("artifacts/validation/shared-candidate-review-ui/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(output);
        var errors=new BindingErrors();var oldLevel=PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors);PresentationTraceSources.DataBindingSource.Switch.Level=SourceLevels.Error;
        var hardware=new UnifiedNoHardware();var vm=new MainWindowViewModel(hardware);
        var window=new MainWindow(vm){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-32000,Top=-32000,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize};
        var root=(FrameworkElement)window.Content;var images=new List<string>();
        try
        {
            window.Show();var items=NoisySharedFixture.Create(.01);var path=Path.Combine(output,"candidate-review.mtproj");
            await new ProjectStore().SaveFileAsync(path,new(items,items[0].Definition.Id));
            Require(await vm.OpenProjectAsync(path),vm.ErrorMessage);vm.UseSharedAdvanced=true;vm.SharedReferenceConfirmed=true;vm.SharedHighOrder="20";
            await vm.ScanSharedAdvancedAsync();Require(vm.AdvancedSharedModal?.Consistency?.Review is not null,vm.ErrorMessage);
            vm.SharedCandidateNoiseConfirmed=true;await vm.AssessSharedConsistencyAsync();vm.SuggestSharedAdvancedCommand.Execute(null);
            var checkedKeys=vm.SharedAdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key).ToArray();Require(checkedKeys.Length>0,vm.ErrorMessage);
            vm.SelectedTab=7;vm.CommonWorkflowStep=1;await Render("overview",1200,820);
            var view=Descendants(root).OfType<AdvancedSharedPanel>().Single();
            var criteria=(Expander)view.FindName("CandidateCriteria");criteria.IsExpanded=true;await Render("criteria",1200,820,criteria);criteria.IsExpanded=false;
            vm.SharedCandidateFilter="待复核";Require(vm.FilteredSharedAdvancedRows.Count>0,"No review candidates");
            await Render("filter-wide",1200,820,(FrameworkElement)view.FindName("CandidateFilterBar"));
            await Render("filter-small",760,600,(FrameworkElement)view.FindName("CandidateFilterBar"));
            await Render("candidate-table-small",760,600,(FrameworkElement)view.FindName("Candidates"));
            Require(checkedKeys.SequenceEqual(vm.SharedAdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key)),"Filtering changed selection");
            vm.SelectPole(checkedKeys.First(k=>vm.SharedAdvancedRows.Single(r=>r.Pole.Key==k).Review?.OverallQualityPassed==false),true);
            var evidence=(Expander)view.FindName("CandidateResponseEvidence");evidence.IsExpanded=true;
            await Render("evidence-wide",1200,820,(FrameworkElement)view.FindName("CandidateChannelTable"));
            await Render("local-plot-small",760,600,(FrameworkElement)view.FindName("CandidateLocalPlot"));
            vm.SharedCandidateChannel=vm.SharedCandidateChannels[1];await Render("other-response-wide",1200,820,(FrameworkElement)view.FindName("CandidateLocalPlot"));
            Require(vm.SharedCandidateLocalPlot?.Series.Count==5,"Local evidence plot missing");
            await vm.ReconstructSharedAdvancedAsync();Require(!vm.HasError,vm.ErrorMessage);vm.AnalysisVersionName="高噪声候选复核";Require(vm.SaveAnalysisVersion(),vm.ErrorMessage);
            Require(await vm.SaveProjectAsync(path),vm.ErrorMessage);Require(await vm.OpenProjectAsync(path),vm.ErrorMessage);
            Require(vm.AdvancedSharedModal?.Consistency?.Review?.Options.NoiseAssumptionsConfirmed==true && vm.AnalysisVersions[0].Snapshot.AdvancedSharedModal?.Consistency?.Review is not null,"Review did not reopen");
            Require(hardware.Calls==0,"Hardware used");Require(errors.Messages.Count==0,string.Join("\n",errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new{HardwareCalls=hardware.Calls,BindingErrors=errors.Messages,Reopened=true,NamedVersionReopened=true,FilterPreservesSelection=true,Screenshots=images},new JsonSerializerOptions{WriteIndented=true}));
            Console.WriteLine("Candidate review UI validation passed: "+output);
        }
        finally{window.DataContext=null;vm.DisposeSignals();window.Close();PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);PresentationTraceSources.DataBindingSource.Switch.Level=oldLevel;}
        async Task Render(string name,int width,int height,FrameworkElement? target=null)
        {
            window.Width=width;window.Height=height;root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);target?.BringIntoView();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);root.UpdateLayout();
            var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(root);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var image=Path.Combine(output,name+".png");using var stream=File.Create(image);encoder.Save(stream);images.Add(image);
        }
    }
}
