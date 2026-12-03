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
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateSingleFrf()
    {
        var output=Path.GetFullPath("artifacts/validation/single-frf/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(output);
        var errors=new BindingErrors();var old=PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors);PresentationTraceSources.DataBindingSource.Switch.Level=SourceLevels.Error;
        var hardware=new UnifiedNoHardware();var vm=new MainWindowViewModel(hardware);
        var window=new MainWindow(vm);PrepareOffscreen(window);var root=(FrameworkElement)window.Content;var images=new List<string>();
        try
        {
            window.Show();var path=Path.Combine(output,"signed-transfer.mtproj");
            await new ProjectStore().SaveFileAsync(path,RealModalFixture.Project(RealModalFixture.Create(true)));
            Require(await vm.OpenProjectAsync(path),vm.ErrorMessage);vm.SelectedTab=2;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            vm.RealMaximumDampingPercent="35";vm.ApplyRealModalDefaults();
            vm.RealModalBoundRows[0].MinimumHz="27.25";vm.RealModalBoundRows[0].MaximumHz="27.25";
            await vm.FitRealModalAsync();Require(vm.AdvancedModal!.CurrentResult==SingleModalResultKind.RealModal,vm.ErrorMessage);
            Require(vm.CurrentEquivalentParameters[0].MassKg>0 && vm.CurrentEquivalentParameters[1].MassKg<0,"Signed equivalents missing");
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var view=Descendants(root).OfType<ModalAnalysisView>().Single();
            var current=(FrameworkElement)view.FindName("CurrentParametersPanel");
            Require(current.TransformToAncestor(root).Transform(new Point()).Y>=0 && current.TransformToAncestor(root).Transform(new Point()).Y<root.ActualHeight,"Result did not scroll into view after calculation");
            if(((FrameworkElement)view.FindName("SettingsCard")).Visibility==Visibility.Visible)
                ((Button)view.FindName("ToggleAnalysisSettings")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ((TabItem)view.FindName("RealDynamicsPanel")).IsSelected=true;
            await Render("fit-settings-small",760,600,(FrameworkElement)view.FindName("RefinementWorkspace"));
            var realPanel=Descendants(root).OfType<RealModalPanel>().Single();
            var details=Descendants(realPanel).OfType<Expander>().Single(e=>Equals(e.Header,"上次计算的范围与停止原因"));
            details.IsExpanded=true;root.UpdateLayout();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await Render("applied-bounds-expanded",760,600,details);
            details.IsExpanded=false;
            vm.RealModalBoundRows[1].MaximumDampingPercent="100";
            Require(!vm.FitRealModalCommand.CanExecute(null),"Invalid bound remained runnable");
            await Render("invalid-bound-small",760,600,(FrameworkElement)Descendants(root).OfType<RealModalPanel>().Single().FindName("RunBlocker"));
            vm.RealModalBoundRows[1].MaximumDampingPercent="45";
            vm.SelectedRealModalSeedSource=vm.RealModalSeedSources.Single(s=>s.Kind==RealModalSeedSource.PreviousRealModal);
            var before=vm.AdvancedModal.RealModal!;
            await vm.FitRealModalAsync();Require(!vm.HasError,vm.ErrorMessage);
            Require(vm.AdvancedModal.RealModal!.Data.SeedSource=="real-modal" && vm.AdvancedModal.RealModal.RelativeError<=before.RelativeError+1e-12,"Continuation lost its starting result");
            await Render("continuation-wide",1200,820,(FrameworkElement)view.FindName("RefinementWorkspace"));
            await Render("parameters-small",760,600,(FrameworkElement)view.FindName("CurrentParametersPanel"));
            await Render("parameters-wide",1200,820,(FrameworkElement)view.FindName("CurrentParametersPanel"));
            vm.AnalysisCurve=vm.Curves.Single(c=>c.Kind==CurveKind.Phase);vm.ShowSingleRefinementComparison=true;
            await Render("phase-small",760,600,(FrameworkElement)view.FindName("ResultPlot"));
            ((Button)view.FindName("ExportCurrentParameters")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(vm.SelectedDynamicsResult.Kind==DynamicsResultSelection.RealModal,"Table export changed result");
            Require(vm.ExportContents.Count==2 && vm.ExportContents.All(c=>c.Kind!=ExportContent.DynamicsPackage),"Unexpected package UI");
            Require(await vm.ExportResultsAsync(Path.Combine(output,"模态参数.csv")),vm.ErrorMessage);
            await Render("export-small",760,600);
            vm.SelectedExportContentKind=ExportContent.DynamicsComparison;Require(await vm.ExportResultsAsync(Path.Combine(output,"频响曲线.csv")),vm.ErrorMessage);
            Require(await vm.SaveProjectAsync(path),vm.ErrorMessage);Require(await vm.OpenProjectAsync(path),vm.ErrorMessage);
            Require(vm.AdvancedModal!.CurrentResult==SingleModalResultKind.RealModal && !vm.IsDirty,"Current choice not restored");
            vm.SelectedTab=2;vm.ComplexMaximumDampingPercent="40";vm.ApplyComplexDefaults();
            vm.ComplexBoundRows[0].MinimumHz="27.25";vm.ComplexBoundRows[0].MaximumHz="27.25";
            await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);Require(!vm.HasError,vm.ErrorMessage);
            ((TabItem)view.FindName("SingleRefinementPanel")).IsSelected=true;
            await Render("complex-settings-small",760,600,(FrameworkElement)view.FindName("RefinementWorkspace"));
            await Render("complex-settings-wide",1200,820,(FrameworkElement)view.FindName("RefinementWorkspace"));
            var complexDetails=(Expander)view.FindName("ComplexAppliedDetails");complexDetails.IsExpanded=true;
            await Render("complex-details-expanded",1200,820,complexDetails);complexDetails.IsExpanded=false;
            foreach(var real in new[]{false,true})
            {
                ((TabItem)view.FindName(real?"RealDynamicsPanel":"SingleRefinementPanel")).IsSelected=true;
                await Render(real?"real-direct-bounds":"complex-direct-bounds",960,700,(FrameworkElement)view.FindName("RefinementWorkspace"));
                var bounds=real?Descendants(realPanel).OfType<ModalBoundsEditor>().Single():Descendants(view).OfType<ComplexModalSettingsPanel>().Single().FindName("SearchBounds") as ModalBoundsEditor;
                var table=(DataGrid)bounds!.FindName("BoundsTable");table.ScrollIntoView(table.Items[0]);root.UpdateLayout();
                var text=Descendants(table).OfType<TextBox>().First(t=>t.IsVisible);
                var beforeText=text.Text;text.Text="bad";text.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                Require(!(real?vm.FitRealModalCommand:vm.FitComplexModalCommand).CanExecute(null),"Direct invalid single bounds did not block fit");
                var currentResult = vm.AdvancedModal!.CurrentResult;
                Require(vm.PrepareCurrentDynamicsExport(), "Cannot prepare current single result");
                vm.SelectedExportContentKind = ExportContent.DynamicsComparison; vm.SelectedTab = 2;
                await vm.ReviewSingleCandidatesAsync(); Require(!vm.HasError, vm.ErrorMessage);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
                Require(Descendants(table).OfType<TextBox>().First(t => t.IsVisible).Text == "bad", "Candidate assessment erased visible single search draft");
                Require(vm.AdvancedModal!.CurrentResult == currentResult && vm.SelectedExportContentKind == ExportContent.DynamicsComparison,
                    "Candidate assessment changed the current single result or export content");
                await Render(real ? "real-after-candidate-review" : "complex-after-candidate-review", 960, 700, (FrameworkElement)view.FindName("RefinementWorkspace"));
                FrameworkElement settingsPanel = real ? realPanel : Descendants(view).OfType<ComplexModalSettingsPanel>().Single();
                await ValidateRefinementRecovery(vm, window, settingsPanel, table, false, real, beforeText, output, images);
                await ValidateRefinementInput(vm, window, settingsPanel, table, false, real, output, images);
                Require((real?vm.RealModalSearchError:vm.ComplexSearchError).Length==0,"Corrected single bounds did not recover");
            }
            await ValidateSinglePresentation(vm, window, view, output, images);
            vm.ClearRealModalCommand.Execute(null);Require(!vm.HasRealModal && vm.HasSingleRefinement,"Real removal damaged complex result");
            vm.ClearSingleRefinementCommand.Execute(null);Require(!vm.HasSingleRefinement && vm.HasAdvancedReconstruction,"Complex removal damaged reconstruction");
            vm.SelectSingleModalResult(SingleModalResultKind.Original);vm.SelectedTab=2;
            await Render("complex-parameter-reason-small",760,600,(FrameworkElement)view.FindName("CurrentParametersPanel"));
            await ValidateSingleNavigation(vm, window, view, path, output, images);
            await ValidateCandidateVisibility(vm, window, false, output, images);
            await ValidateModalScanDraft(vm, window, false, false, output, images);
            await ValidateModalFocus(vm, window, false, false, output, images);
            await ValidateRefinementResultNavigation(vm, window, 0, output, images);
            await ValidateRefinementTables(vm, window, false, output, images);
            await ValidateBoundFields(vm, window, 0, output, images);
            await ValidateExportInteraction(vm, window, false, false, output, images);
            await ValidateModalResultReset(vm, window, false, false, output, images);
            await ValidateModalScanInput(vm, window, false, false, output, images);
            await ValidateModalSelection(vm, window, false, false, output, images);
            await ValidateModalPlots(vm, window, 0, output, images);
            await ValidateModalTableReturn(vm, window, 0, output, images);
            await ValidateModalTableSort(vm, window, 0, output, images);
            await ValidateModalViewerLayout(vm, window, 0, output, images);
            await ValidateModalViewerActions(vm, window, 0, output, images);
            await ValidateModalViewRange(vm, window, 0, output, images);
            await ValidateModalViewHistory(vm, window, 0, output, images);
            await ValidateModalVerticalView(vm, window, 0, output, images);
            await ValidateModalViewerScroll(vm, window, 0, output, images);
            await ValidateLocalSinglePresentation(vm, window, output, images);
            foreach (var methodPath in new[] { 0, 4 }) await ValidateModalPageReturn(vm, window, methodPath, output, images);
            await ValidateSingleMethodNavigation(vm, window, output, images);
            Require(hardware.Calls==0,"Hardware used");Require(errors.Messages.Count==0,string.Join("\n",errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new {HardwareCalls=hardware.Calls,BindingErrors=errors.Messages,Screenshots=images,Reopened=true,LinkedViewer=true,AllResultKinds=true,CopyMatchesExport=true,SystemClipboardModified=false},new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine("Single FRF validation passed: "+output);
        }
        finally {window.DataContext=null;vm.DisposeSignals();window.Close();PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);PresentationTraceSources.DataBindingSource.Switch.Level=old;}
        async Task Render(string name,int width,int height,FrameworkElement? target=null)
        {
            window.Width=width;window.Height=height;root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);root.UpdateLayout();
            if(target is not null)
            {
                var scroll=(ScrollViewer)Descendants(root).OfType<ModalAnalysisView>().Single().FindName("ResultsScroll");
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset+target.TransformToAncestor(scroll).Transform(new Point()).Y);
            }
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);root.UpdateLayout();
            var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(root);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));var file=Path.Combine(output,name+".png");
            using var stream=File.Create(file);encoder.Save(stream);images.Add(file);
        }
    }
}
