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
using ModalTesting.Storage.Exports;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateSingleRefinementUi()
    {
        var output=Path.GetFullPath("artifacts/validation/single-refinement-ui/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors=new BindingErrors(); var oldLevel=PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level=SourceLevels.Error;
        var hardware=new UnifiedNoHardware(); var vm=new MainWindowViewModel(hardware);
        var window=new MainWindow(vm) { ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-32000,Top=-32000,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize };
        var root=(FrameworkElement)window.Content; var images=new List<string>();
        try
        {
            window.Show();
            var m=NoisySharedFixture.Create(.001)[1];
            var project=Path.Combine(output,"single.mtproj");await new ProjectStore().SaveFileAsync(project,new ModalProject([m],m.Definition.Id));
            Require(await vm.OpenProjectAsync(project),vm.ErrorMessage);vm.AnalysisMethod=vm.AnalysisMethods.Single(m=>m.Kind==AnalysisFitKind.Advanced);vm.AdvancedHighOrder="20";
            await vm.RunAnalysisAsync();vm.SuggestAdvancedCommand.Execute(null);await vm.ReconstructAdvancedAsync();
            Require(vm.HasAdvancedReconstruction,vm.ErrorMessage);vm.SingleNoiseConfirmed=true;await vm.RefineSingleAsync(SharedRefinementWeighting.H1OutputNoise);
            Require(vm.HasSingleRefinement,vm.ErrorMessage);
            await Render("advanced-wide",1200,820); await Render("advanced-compact",900,680); await Render("advanced-small",760,600);
            var view=Descendants(root).OfType<ModalAnalysisView>().Single(); ((Expander)view.FindName("CandidateListPanel")).IsExpanded=true; ((FrameworkElement)view.FindName("AdvancedPoles")).BringIntoView(); await Render("candidates-small",760,600);
            var panel=(Expander)view.FindName("SingleRefinementPanel");panel.IsExpanded=true;panel.UpdateLayout();
            ((Button)view.FindName("SingleRefinementNavigation")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Render("refinement-small",760,600);
            var adopt = (Button)view.FindName("AdoptSingleRefinementButton");
            var restore = (Button)view.FindName("UseSingleReconstructionButton");
            Require(adopt.IsEnabled && !restore.IsEnabled && !vm.AdvancedModal!.RefinementAdopted, "Calculated refinement was silently adopted or adoption controls unavailable");
            adopt.Command.Execute(null);
            Require(vm.AdvancedModal!.RefinementAdopted && !adopt.IsEnabled && restore.IsEnabled, "Adoption action did not update state");
            await Render("adopted-small",760,600,(FrameworkElement)view.FindName("SingleAdoptionStatusText"));
            Require(adopt.ActualWidth > 40 && restore.ActualWidth > 40, "Adoption controls collapsed");
            Require(vm.ShowSingleRefinementComparison, "Current refinement comparison should be visible");
            await Render("current-parameters-small",760,600,(FrameworkElement)view.FindName("CurrentParametersPanel"));
            ((FrameworkElement)view.FindName("SingleRefinementParameters")).BringIntoView();await Render("parameters-wide",1200,820);
            ((Button)view.FindName("ToggleAnalysisSettings")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Render("review-small",760,600,(FrameworkElement)view.FindName("SingleReviewPlotView"));
            vm.AnalysisCurve=vm.Curves.Single(c=>c.Kind==CurveKind.Phase);((FrameworkElement)view.FindName("ResultPlot")).BringIntoView();await Render("phase-small",760,600);
            Require(await vm.SaveProjectAsync(project),vm.ErrorMessage);Require(await vm.OpenProjectAsync(project),vm.ErrorMessage);Require(vm.HasSingleRefinement && vm.AdvancedModal!.RefinementAdopted,"Single refinement adoption did not reopen");
            Require(vm.SetSingleRefinementAdoption(false), vm.ErrorMessage);
            Require(vm.HasSingleRefinement && !vm.AdvancedModal!.RefinementAdopted, "Restoring reconstruction removed refinement");
            foreach (var row in vm.AdvancedRows.Where(r => r.Included).Skip(1)) row.Included = false;
            await vm.ReconstructAdvancedAsync(); vm.SingleNoiseConfirmed = true; await vm.RefineSingleAsync(SharedRefinementWeighting.H1OutputNoise);
            Require(!vm.AdoptSingleRefinementCommand.CanExecute(null) && vm.SingleAdoptionStatus.Contains("需复核"), "Incomplete model could be adopted");
            panel.IsExpanded = true; await Render("review-required-small",760,600,(FrameworkElement)view.FindName("SingleAdoptionStatusText"));
            vm.ExportSingleRefinementCommand.Execute(null);
            Require(vm.IsDynamicsExport && vm.SelectedDynamicsResult.Kind == DynamicsResultSelection.Refinement, "Refinement export did not select refinement");
            await Render("export-refinement-small",760,600);
            var exportView=Descendants(root).OfType<ExportView>().Single();
            Require(((TextBlock)exportView.FindName("MassNotice")).Text.Contains("等效质量"),"Mass availability is not visible in export header");
            var resultSelector=(ComboBox)exportView.FindName("DynamicsResultSelector");
            Require(((ComboBox)exportView.FindName("Contents")).SelectedItem is ExportContentOption { Kind: ExportContent.DynamicsParameters },"Export content appears blank or selects a different result");
            Require(resultSelector.IsVisible && resultSelector.IsEnabled && resultSelector.Items.Count==2, "Explicit result selector missing");
            Require(((Button)exportView.FindName("SaveExportButton")).IsEnabled,"Review-required export was blocked");
            Require(((CheckBox)exportView.FindName("EnglishTableToggle")).IsChecked==false,"Chinese table is not the default");
            Require(((Button)exportView.FindName("OpenDynamicsParameters")).IsVisible,"Missing real modal navigation action");
            vm.OpenRealModalFromExportCommand.Execute(null);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            view=Descendants(root).OfType<ModalAnalysisView>().Single();
            Require(vm.SelectedTab==2 && ((Expander)view.FindName("RealDynamicsPanel")).IsExpanded,"Export could not open real modal parameters");
            await Render("real-modal-from-export",760,600,(FrameworkElement)view.FindName("RealDynamicsPanel"));
            vm.ExportSingleRefinementCommand.Execute(null);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            exportView=Descendants(root).OfType<ExportView>().Single();
            resultSelector=(ComboBox)exportView.FindName("DynamicsResultSelector");
            var saveButton=(Button)exportView.FindName("SaveExportButton");
            Require(saveButton.TransformToAncestor(root).Transform(new Point(0,saveButton.ActualHeight)).Y <= root.ActualHeight,"Export action below the viewport");
            vm.SelectedExportContent=vm.ExportContents.Single(c=>c.Kind==ExportContent.DynamicsPackage);
            Require(await vm.ExportResultsAsync(Path.Combine(output,"refinement-model.zip")),vm.ErrorMessage);
            Require(!vm.AdvancedModal!.RefinementAdopted,"Export silently adopted refinement");
            await Render("export-package-wide",1200,820);
            resultSelector.SelectedItem=vm.DynamicsResults.Single(r=>r.Kind==DynamicsResultSelection.Original);
            Require(vm.SelectedDynamicsResult.Kind==DynamicsResultSelection.Original,"Result selection did not update model");
            Require(await vm.ExportResultsAsync(Path.Combine(output,"original-model.zip")),vm.ErrorMessage);
            await Render("export-original-small",760,600);
            vm.SelectedTab=2;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);view=Descendants(root).OfType<ModalAnalysisView>().Single();
            vm.AnalysisMinimum="-";Require(vm.SingleScanPending && !vm.RefineSingleEqualCommand.CanExecute(null),"Stale settings not guarded");await Render("pending-settings",900,680);
            vm.AnalysisMinimum = "20";
            vm.AdvancedIdentification = vm.ModalIdentificationMethods.Single(m => m.Method == ModalIdentificationMethod.VectorFitting);
            await vm.RunAnalysisAsync(); Require(vm.AdvancedModal?.Options.Method == ModalIdentificationMethod.VectorFitting, vm.ErrorMessage);
            Require(vm.AdvancedModal!.Orders.All(o => o.Failure is not null || o.VectorFitting is not null), "Missing VF diagnostics");
            if (((FrameworkElement)view.FindName("SettingsCard")).Visibility != Visibility.Visible)
                ((Button)view.FindName("ToggleAnalysisSettings")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ((FrameworkElement)view.FindName("IdentificationSelector")).BringIntoView();
            await Render("vf-settings-wide",1200,820);
            await Render("vf-stability-small",760,600,(FrameworkElement)view.FindName("StabilityPlot"));
            var realProject=Path.Combine(output,"real-source.mtproj");
            await new ProjectStore().SaveFileAsync(realProject,RealModalFixture.Project(RealModalFixture.Create(transfer:true)));
            Require(await vm.OpenProjectAsync(realProject),vm.ErrorMessage);await vm.FitRealModalAsync();Require(vm.HasRealModal,vm.ErrorMessage);
            ((Button)view.FindName("RealModalNavigation")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(((FrameworkElement)view.FindName("SettingsCard")).Visibility==Visibility.Visible)
                ((Button)view.FindName("ToggleAnalysisSettings")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Render("real-modal-small",760,600,(FrameworkElement)view.FindName("RealDynamicsPanel"));
            await Render("real-modal-wide",1200,820,(FrameworkElement)view.FindName("RealDynamicsPanel"));
            var realPanel=Descendants(root).OfType<RealModalPanel>().Single();
            await Render("real-modal-parameters-small",760,600,(FrameworkElement)realPanel.FindName("ParameterTable"));
            Require(((ComboBox)realPanel.FindName("BasisSelector")).SelectedValue is RealModalBasis.TransferUnitMass,"Real modal convention selector blank");
            Require(vm.RealModalParameters.All(p=>p.MassKg==1) && vm.RealModalParameters.Any(p=>p.ResponseGain<0),"Transfer normalization or signs lost");
            vm.AnalysisCurve=vm.Curves.Single(c=>c.Kind==CurveKind.Phase);await Render("real-modal-phase",1200,820,(FrameworkElement)realPanel.FindName("FitPlot"));
            vm.ExportRealModalCommand.Execute(null);Require(vm.SelectedDynamicsResult.Kind==DynamicsResultSelection.RealModal,"Real result export not selected");
            Require(await vm.ExportResultsAsync(Path.Combine(output,"real-model.zip")),vm.ErrorMessage);await Render("real-export-small",760,600);
            Require(await vm.SaveProjectAsync(realProject),vm.ErrorMessage);Require(await vm.OpenProjectAsync(realProject),vm.ErrorMessage);
            Require(vm.HasRealModal && vm.SelectedRealModalBasisKind==RealModalBasis.TransferUnitMass,"Real modal fit did not reopen");
            vm.ExportAnalysisCommand.Execute(null);Require(vm.SelectedDynamicsResult.Kind==DynamicsResultSelection.RealModal,"Top export lost existing real modal parameters");
            Require(await vm.ExportResultsAsync(Path.Combine(output,"实模态参数.csv")),vm.ErrorMessage);
            var directProject=Path.Combine(output,"direct-source.mtproj");
            await new ProjectStore().SaveFileAsync(directProject,RealModalFixture.Project(RealModalFixture.Create(transfer:false,polarity:-1),drivingPoint:true));
            Require(await vm.OpenProjectAsync(directProject),vm.ErrorMessage);
            vm.SelectedRealModalBasisKind=RealModalBasis.DrivingPoint;vm.RealModalReverseForce=true;await vm.FitRealModalAsync();
            Require(vm.HasRealModal && Math.Abs(vm.RealModalParameters[0].MassKg!.Value-2)<.001,vm.ErrorMessage);
            vm.ExportRealModalCommand.Execute(null);Require(await vm.ExportResultsAsync(Path.Combine(output,"direct-model.zip")),vm.ErrorMessage);
            Require(await vm.SaveProjectAsync(directProject),vm.ErrorMessage);
            Require(hardware.Calls==0,"Hardware used"); Require(errors.Messages.Count==0,string.Join("\n",errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new { HardwareCalls=hardware.Calls,BindingErrors=errors.Messages,VectorFittingVerified=true,Reopened=true,AdoptionRoundTrip=true,ReviewRequiredBlocked=true,ReviewRequiredExported=true,ExplicitDynamicsSelection=true,RealModalVerified=true,Screenshots=images },new JsonSerializerOptions{WriteIndented=true}));
            Console.WriteLine("Single refinement UI validation passed: "+output);
        }
        finally { window.DataContext=null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level=oldLevel; }
        async Task Render(string name,int width,int height,FrameworkElement? target=null)
        {
            window.Width=width; window.Height=height; root.Measure(new Size(width,height)); root.Arrange(new Rect(0,0,width,height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            if(target is not null)
            {
                var scroll=Descendants(root).OfType<ModalAnalysisView>().Select(v=>(ScrollViewer)v.FindName("ResultsScroll")).Single();
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset+target.TransformToAncestor(scroll).Transform(new Point()).Y);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);root.UpdateLayout();
            }
            var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32); image.Render(root); var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
            var path=Path.Combine(output,name+".png"); using var stream=File.Create(path); encoder.Save(stream); images.Add(path);
        }
    }
}
