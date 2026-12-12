using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
internal static partial class Program
{
    private static async Task ValidateIdentificationFeedback()
    {
        static async Task Idle(){await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);}
        var output=Path.GetFullPath("artifacts/validation/identification-feedback-0792");Directory.CreateDirectory(output);
        var errors=new BindingErrors();var old=PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors);PresentationTraceSources.DataBindingSource.Switch.Level=SourceLevels.Error;
        var hardware=new UnifiedNoHardware();var images=new List<string>();
        try
        {
            for(var kind=0;kind<7;kind++)
            {
                var common=kind>=4;var local=kind<2||kind==4;
                var vm=new MainWindowViewModel(hardware);var window=new MainWindow(vm);PrepareOffscreen(window);
                try
                {
                    ModalProject project;
                    if(local){var items=SharedModalFixture.Create(modes:kind==0?1:2);project=new(items,items[0].Definition.Id,sharedModal:common?SharedModalFixture.Exact(items):null);}
                    else project=ModalPlotFixture.Create(common?kind==6?2:1:0);
                    var path=Path.Combine(output,$"input-{kind}.mtproj");await new ProjectStore().SaveFileAsync(path,project);Require(await vm.OpenProjectAsync(path),vm.ErrorMessage);
                    if(!common){vm.AnalysisMethod=vm.AnalysisMethods[kind<2?kind:2];if(local){vm.AnalysisMinimum="95";vm.AnalysisMaximum=kind==0?"145":"205";vm.AnalysisSeeds="120,175";}if(kind==3)vm.AdvancedIdentification=vm.ModalIdentificationMethods.Single(m=>m.Method==ModalIdentificationMethod.VectorFitting);}
                    vm.SelectedTab=common?7:2;if(common)vm.CommonWorkflowStep=kind==4?0:1;
                    window.Show();await Idle();
                    var field=local?common?nameof(vm.SharedSeeds):nameof(vm.AnalysisMinimum):common?kind==6?nameof(vm.PolyHighDegree):nameof(vm.SharedHighOrder):nameof(vm.AdvancedHighOrder);
                    var box=Descendants(window).OfType<TextBox>().Single(t=>t.IsVisible&&t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path==field);
                    var previous=box.Text;box.SetCurrentValue(TextBox.TextProperty,"bad");box.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                    if(kind==4)vm.CommonWorkflowStep=1;await Idle();
                    var feedback=Descendants(window).OfType<IdentificationInputFeedback>().Single(f=>f.IsVisible);
                    var command=common?kind==4?vm.FitSharedCommand:kind==6?vm.ScanPolyCommand:vm.ScanSharedAdvancedCommand:vm.RunAnalysisCommand;
                    var button=Descendants(window).OfType<Button>().Single(b=>b.IsVisible&&ReferenceEquals(b.Command,command));
                    Require(!button.IsEnabled&&feedback.IsBlocking&&feedback.Message.Length>0,"Invalid input feedback disagrees with action");
                    foreach(var width in new[]{1200,760})
                    {
                        window.Width=width;window.Height=width==760?600:820;await Idle();
                        if(!common)
                        {
                            var view=Descendants(window).OfType<ModalAnalysisView>().Single();var scroll=(ScrollViewer)view.FindName("SettingsScroll");
                            scroll.ScrollToEnd();await Idle();CheckVisible(feedback,window);scroll.ScrollToTop();await Idle();
                        }
                        CheckVisible(feedback,window);CheckVisible(button,window);
                        var file=Path.Combine(output,$"blocking-{kind}-{width}.png");await RenderVersionWindow(window,file,width,(int)window.Height);images.Add(file);
                    }
                    box.SetCurrentValue(TextBox.TextProperty,previous);box.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();await Idle();
                    Require(button.IsEnabled&&!feedback.IsVisible&&feedback.Message.Length==0,"Corrected input did not clear feedback");
                    if(kind==1)
                    {
                        vm.AnalysisSeeds="";await Idle();Require(!button.IsEnabled&&vm.AutoAnalysisCommand.CanExecute(null)&&feedback.IsVisible&&!feedback.IsBlocking,"Optional seeds are shown as blocking");
                        var file=Path.Combine(output,"automatic-760.png");await RenderVersionWindow(window,file,760,600);images.Add(file);
                    }
                    if(kind==4)
                    {
                        var editor=vm.CreateLocalBoundsEditor(true)!;editor.Rows[0].MaximumDampingPercent="40";vm.ApplyLocalBounds(editor,true);await Idle();
                        var label=Descendants(window).OfType<TextBlock>().Single(t=>t.GetBindingExpression(TextBlock.TextProperty)?.ParentBinding.Path.Path==nameof(vm.SharedLocalBoundsSummary));
                        Require(label.Text=="已自定义范围","Custom label missing");Require(vm.RestoreLocalFitSettings(true),"Common input restore failed");await Idle();
                        Require(label.Text=="默认范围 · 可逐阶调整","Common restored label is stale");
                    }
                }
                finally{window.DataContext=null;vm.DisposeSignals();window.Close();}
            }
            Require(errors.Messages.Count==0&&hardware.Calls==0,string.Join("\n",errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new{Status="passed",HardwareCalls=hardware.Calls,BindingErrors=errors.Messages,Images=images},new JsonSerializerOptions{WriteIndented=true}));
            Console.WriteLine("Identification feedback UI passed: "+output);
        }
        finally{PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);PresentationTraceSources.DataBindingSource.Switch.Level=old;}
        static void CheckVisible(FrameworkElement control,Window window)
        {
            var r=control.TransformToAncestor(window).TransformBounds(new Rect(control.RenderSize));
            Require(control.IsVisible&&r.Height>0&&r.Left>=0&&r.Right<=window.ActualWidth&&r.Top>=0&&r.Bottom<=window.ActualHeight,"Input error or action is outside the viewport");
        }
    }
}
