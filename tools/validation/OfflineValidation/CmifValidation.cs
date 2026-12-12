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
    private static async Task ValidateCmif()
    {
        var output=Path.GetFullPath("artifacts/validation/cmif/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(output);
        var errors=new BindingErrors();var old=PresentationTraceSources.DataBindingSource.Switch.Level;PresentationTraceSources.DataBindingSource.Listeners.Add(errors);PresentationTraceSources.DataBindingSource.Switch.Level=SourceLevels.Error;
        var hardware=new UnifiedNoHardware();var vm=new MainWindowViewModel(hardware);var window=new MainWindow(vm){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-32000,Top=-32000,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize};
        var root=(FrameworkElement)window.Content;var images=new List<string>();
        try
        {
            window.Show();var items=CmifFixture.Create(secondHz:102);var path=Path.Combine(output,"matrix.mtproj");await new ProjectStore().SaveFileAsync(path,new ModalProject(items,items[0].Definition.Id));
            Require(await vm.OpenProjectAsync(path),vm.ErrorMessage);vm.SelectedTab=7;vm.UseSharedAdvanced=true;vm.SharedMinimum="80";vm.SharedMaximum="120";vm.MatrixConditionsConfirmed=true;
            await vm.CalculateCmifAsync();Require(vm.Cmif is not null,vm.ErrorMessage);
            var panel=Descendants(root).OfType<FrfMatrixPanel>().Single();var section=(Expander)panel.FindName("MatrixSection");section.IsExpanded=true;
            ((Expander)panel.FindName("CmifSection")).IsExpanded=true;
            var grid=(DataGrid)panel.FindName("MatrixGrid");grid.BringIntoView();await Render("matrix-wide",1200,820);grid.BringIntoView();await Render("matrix-small",760,600);
            ((FrameworkElement)panel.FindName("MatrixPlot")).BringIntoView();await Render("cmif-small",760,600);
            var plotView=(OxyPlot.Wpf.PlotView)panel.FindName("MatrixPlot");
            foreach(var width in new[]{1200,760})
            {
                await Render($"cmif-layout-{width}",width,width==760?600:820);
                Require(plotView.IsVisible,"CMIF plot is hidden");
                for(var i=0;i<plotView.Model.Series.Count;i++)
                {
                    await ShowDiagnosticTracker(window,plotView,i);
                    await Render($"cmif-tracker-{width}-{i}",width,width==760?600:820);
                    ((OxyPlot.IPlotView)plotView).HideTracker();
                }
                plotView.Model.Axes[0].Zoom(100,100.00001);
                var reset=(Button)panel.FindName("CmifResetZoom");Require(reset.IsEnabled && ReferenceEquals(reset.Command,vm.ResetCmifZoomCommand),"CMIF reset binding missing");
                reset.Command.Execute(null);
                await Render($"cmif-reset-{width}",width,width==760?600:820);
                Require(plotView.Model.Axes[0].ActualMinimum==80 && plotView.Model.Axes[0].ActualMaximum==120,"CMIF reset lost calculated band");
            }
            vm.SharedMaximum="110";Require(vm.CmifNeedsRecalculation && vm.CmifSettingsStatus.Contains("计算频段"),"Stale frequency range not shown");
            await Render("state-small",760,600);vm.SharedMaximum="120";Require(!vm.CmifNeedsRecalculation,"Restored draft incorrectly stale");
            Require(await vm.SaveProjectAsync(path),vm.ErrorMessage);Require(await vm.OpenProjectAsync(path),vm.ErrorMessage);Require(vm.Cmif?.Input.Layout.Columns.Count==2,"Matrix not restored");
            vm.SharedSelections[0].IsSelected=false;Require(vm.MatrixInspection.Contains("缺失") && vm.CmifSettingsStatus.Contains("勾选频响项"),"Missing cell not shown");section.IsExpanded=true;grid.BringIntoView();await Render("missing-small",760,600);
            foreach(var single in new[]{false,true})
            {
                var zero=CmifFixture.Create(gain:0).Where(m=>!single || m.Definition.Excitation.Code=="F1").ToArray();
                var zeroPath=Path.Combine(output,$"zero-{single}.mtproj");
                await new ProjectStore().SaveFileAsync(zeroPath,new ModalProject(zero,zero[0].Definition.Id));
                Require(await vm.OpenProjectAsync(zeroPath),vm.ErrorMessage);vm.SelectedTab=7;vm.CommonWorkflowStep=0;
                vm.SharedMinimum="80";vm.SharedMaximum="120";vm.MatrixConditionsConfirmed=true;await vm.CalculateCmifAsync();
                Require(vm.HasCmif && vm.CmifPlotNotice.Contains("正值"),vm.ErrorMessage);
                ((Expander)panel.FindName("MatrixSection")).IsExpanded=true;((Expander)panel.FindName("CmifSection")).IsExpanded=true;
                foreach(var width in new[]{1200,760})
                {
                    await Render($"cmif-zero-{single}-{width}",width,width==760?600:820);
                    Require(((TextBlock)panel.FindName("CmifPlotNotice")).IsVisible,"Empty CMIF guidance hidden");
                    var notice=(TextBlock)panel.FindName("CmifPlotNotice");var rect=notice.TransformToAncestor(window).TransformBounds(new Rect(notice.RenderSize));
                    Require(rect.Top>=0 && rect.Bottom<=window.ActualHeight && rect.Left>=0 && rect.Right<=window.ActualWidth,"Empty CMIF guidance outside viewport");
                    Require(vm.CmifPlot!.Axes[0].ActualMinimum==80 && vm.CmifPlot.Axes[0].ActualMaximum==120,"Empty CMIF used default axes");
                }
            }
            Require(hardware.Calls==0,"Hardware used");Require(errors.Messages.Count==0,string.Join("\n",errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new{HardwareCalls=hardware.Calls,BindingErrors=errors.Messages,Reopened=true,MissingDetected=true,Curves=vm.Cmif!.SingularValues[0].Count,Screenshots=images},new JsonSerializerOptions{WriteIndented=true}));
            Console.WriteLine("CMIF validation passed: "+output);
        }
        finally{window.DataContext=null;vm.DisposeSignals();window.Close();PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);PresentationTraceSources.DataBindingSource.Switch.Level=old;}
        async Task Render(string name,int width,int height)
        {
            window.Width=width;window.Height=height;root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);root.UpdateLayout();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);root.UpdateLayout();
            var panel=Descendants(root).OfType<FrfMatrixPanel>().Single();
            ((FrameworkElement)panel.FindName(name.StartsWith("cmif") ? "MatrixPlot" : name.StartsWith("state") ? "MatrixResultState" : "MatrixGrid")).BringIntoView();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);root.UpdateLayout();
            var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);image.Render(root);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
            var path=Path.Combine(output,name+".png");using var stream=File.Create(path);encoder.Save(stream);images.Add(path);
        }
    }
}
