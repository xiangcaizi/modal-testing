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
    private static async Task ValidateAdvancedModal()
    {
        var output=Path.GetFullPath("artifacts/validation/advanced-modal/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors=new BindingErrors(); var oldLevel=PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level=SourceLevels.Error;
        var hardware=new UnifiedNoHardware(); var vm=new MainWindowViewModel(hardware);
        var window=new MainWindow(vm) { ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-32000,Top=-32000,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize };
        var root=(FrameworkElement)window.Content; var images=new List<string>();
        try
        {
            window.Show();
            var data=new FrequencyResponse(Enumerable.Range(0,1001).Select(i=>
            {
                var f=10+.49*i; return new FrfSample(f,new[]{70d,145,152,240,335,420}.Select((hz,j)=>new FittedMode(hz,.008+.001*j,1e-7/(j+1)).ResponseAt(f)).Aggregate(new Complex(1e-9,0),(a,b)=>a+b));
            }),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"自动验收：六模态解析频响（非实测）");
            var project=Path.Combine(output,"advanced.mtproj"); await new ProjectStore().SaveFileAsync(project,new ModalProject(data,null,null,new(10,500,CurveKind.Magnitude),null));
            Require(await vm.OpenProjectAsync(project),vm.ErrorMessage); vm.AnalysisMethod=vm.AnalysisMethods.Single(m=>m.Kind==AnalysisFitKind.Advanced);
            await vm.RunAnalysisAsync(); Require(vm.HasAdvancedScan,vm.ErrorMessage); vm.SuggestAdvancedCommand.Execute(null); await vm.ReconstructAdvancedAsync();
            Require(vm.HasAdvancedReconstruction,vm.ErrorMessage); Require(vm.AdvancedModal!.RelativeError<.02,"Reconstruction failed");
            await Render("advanced-wide",1200,820); await Render("advanced-compact",900,680); await Render("advanced-small",760,600);
            var view=Descendants(root).OfType<ModalAnalysisView>().Single();
            var curves=(Button)view.FindName("ViewComputedCurves"); Require(curves.IsEnabled,"Computed curves are inaccessible");
            curves.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Render("computed-curves-small",760,600);
            var resultPlot=(FrameworkElement)view.FindName("CurrentParametersPanel"); var scroll=(ScrollViewer)view.FindName("ResultsScroll");
            Require(resultPlot.TransformToAncestor(scroll).Transform(new Point()).Y < 5,"Curve navigation did not reach the result");
            ((Expander)view.FindName("CandidateListPanel")).IsExpanded=true; ((FrameworkElement)view.FindName("AdvancedPoles")).BringIntoView(); await Render("candidates-small",760,600);
            Require(await vm.SaveProjectAsync(project),vm.ErrorMessage); Require(await vm.OpenProjectAsync(project),vm.ErrorMessage); Require(vm.HasAdvancedReconstruction,"Advanced result did not reopen");
            vm.AnalysisMinimum="-"; await vm.RunAnalysisAsync(); Require(vm.HasAdvancedReconstruction,"Invalid input destroyed result"); await Render("invalid-band",900,680);
            Require(hardware.Calls==0,"Hardware used"); Require(errors.Messages.Count==0,string.Join("\n",errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new { HardwareCalls=hardware.Calls,BindingErrors=errors.Messages,Frequencies=vm.AdvancedModal!.SelectedPoles.Select(p=>p.FrequencyHz),vm.AdvancedModal.RelativeError,Reopened=true,Screenshots=images },new JsonSerializerOptions{WriteIndented=true}));
            Console.WriteLine("Advanced modal validation passed: "+output);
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
