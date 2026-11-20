using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateAdvancedShared()
    {
        var output=Path.GetFullPath("artifacts/validation/advanced-shared/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors=new BindingErrors(); var oldLevel=PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level=SourceLevels.Error;
        var hardware=new UnifiedNoHardware(); var vm=new MainWindowViewModel(hardware);
        var window=new MainWindow(vm) { ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-32000,Top=-32000,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize };
        var root=(FrameworkElement)window.Content; var images=new List<string>();
        try
        {
            window.Show();
            var items=AdvancedSharedFixture.Create();
            var project=Path.Combine(output,"shared.mtproj"); await new ProjectStore().SaveFileAsync(project,new ModalProject(items,items[0].Definition.Id));
            Require(await vm.OpenProjectAsync(project),vm.ErrorMessage); vm.UseSharedAdvanced=true; vm.SharedReferenceConfirmed=true;
            await vm.ScanSharedAdvancedAsync(); Require(vm.AdvancedSharedModal is not null,vm.ErrorMessage); vm.SuggestSharedAdvancedCommand.Execute(null); await vm.ReconstructSharedAdvancedAsync();
            Require(vm.AdvancedSharedModal!.Scan.Selected.Count==6,vm.ErrorMessage); Require(vm.AdvancedSharedModal.EqualChannelError<.02,"Reconstruction failed");
            await Render("shared-wide",1200,820); await Render("shared-compact",900,680); await Render("shared-small",760,600);
            var view=Descendants(root).OfType<AdvancedSharedPanel>().Single(); ((FrameworkElement)view.FindName("Candidates")).BringIntoView(); await Render("candidates-small",760,600);
            var pole=vm.AdvancedSharedModal!.Scan.SelectedPoles.Last();var plotView=(OxyPlot.Wpf.PlotView)view.FindName("StabilityPlot");
            var x=plotView.Model.Axes.First(a=>a.Position==OxyPlot.Axes.AxisPosition.Bottom);var y=plotView.Model.Axes.First(a=>a.Position==OxyPlot.Axes.AxisPosition.Left);
            var hit=typeof(AdvancedSharedPanel).Assembly.GetType("ModalTesting.Desktop.Views.PolePlotInteraction")!.GetMethod("Hit",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!;
            var key=(string?)hit.Invoke(null,[plotView,new Point(x.Transform(pole.FrequencyHz),y.Transform(pole.Order)),vm.SharedAdvancedRows]);Require(key==pole.Key,"Plot pixel hit mismatch");
            vm.SelectPole(key!,true);((DataGrid)view.FindName("Candidates")).ScrollIntoView(vm.SharedCandidate);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Require(((DataGrid)view.FindName("Candidates")).SelectedItem==vm.SharedCandidate,"Table selection did not follow plot");
            Require(vm.SharedAdvancedFitPlot!.Annotations.Count==1,"Reconstruction did not mark selected frequency");
            ((FrameworkElement)view.FindName("CandidateDetail")).BringIntoView(); await Render("candidate-evidence-small",760,600);
            var pairChecks=(Expander)view.FindName("PairChecks");pairChecks.IsExpanded=true;pairChecks.BringIntoView();await Render("mode-pairs-small",760,600);
            ((FrameworkElement)view.FindName("ChannelErrors")).BringIntoView(); await Render("reconstruction-small",760,600);
            vm.SharedCurve="相位";vm.SetSharedCursor(100);((FrameworkElement)view.FindName("FitPlot")).BringIntoView();await Render("phase-small",760,600);
            vm.FocusSharedPoleCommand.Execute(null);await Render("phase-wide",1200,820);
            Require(vm.SharedAdvancedFitPlot!.Annotations.Any(a=>Equals(a.Tag,"shared-cursor")),"Shared cursor missing");
            vm.SharedHighOrder="3";Require(!vm.ScanSharedAdvancedCommand.CanExecute(null) && vm.SharedInputError.Length>0,"Invalid order not detected early");vm.SharedHighOrder="24";
            Require(await vm.SaveProjectAsync(project),vm.ErrorMessage); Require(await vm.OpenProjectAsync(project),vm.ErrorMessage); Require(vm.AdvancedSharedModal?.Scan.Selected.Count==6,"Shared result did not reopen");
            Require(vm.AdvancedSharedModal!.Consistency is not null && vm.SharedModePairs.Count==15,"Consistency evidence or pair diagnostics missing");
            Require(vm.SharedAdvancedRows.Any(r=>r.Consistency?.Consecutive>=2),"No jointly stable evidence");
            vm.SharedMaximum="-"; await vm.ScanSharedAdvancedAsync(); Require(vm.AdvancedSharedModal?.Scan.Selected.Count==6,"Invalid input destroyed result");
            Require(hardware.Calls==0,"Hardware used"); Require(errors.Messages.Count==0,string.Join("\n",errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new { HardwareCalls=hardware.Calls,BindingErrors=errors.Messages,Frequencies=vm.AdvancedSharedModal!.Scan.SelectedPoles.Select(p=>p.FrequencyHz),vm.AdvancedSharedModal.EqualChannelError,ConsistencyReopened=vm.AdvancedSharedModal.Consistency is not null,JointStable=vm.AdvancedSharedModal.Consistency!.Evidence.Count(e=>e.Consecutive>=2),PairChecks=vm.SharedModePairs.Count,Reopened=true,Screenshots=images },new JsonSerializerOptions{WriteIndented=true}));
            Console.WriteLine("Advanced shared validation passed: "+output);
        }
        finally { window.DataContext=null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level=oldLevel; }
        async Task Render(string name,int width,int height)
        {
            window.Width=width; window.Height=height; root.Measure(new Size(width,height)); root.Arrange(new Rect(0,0,width,height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32); image.Render(root); var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
            var path=Path.Combine(output,name+".png"); using var stream=File.Create(path); encoder.Save(stream); images.Add(path);
        }
    }
}
