using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateMatrixDynamics()
    {
        var output=Path.GetFullPath("artifacts/validation/matrix-dynamics/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(output);
        var errors=new BindingErrors();var old=PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors);PresentationTraceSources.DataBindingSource.Switch.Level=SourceLevels.Error;
        var hardware=new UnifiedNoHardware();var vm=new MainWindowViewModel(hardware);
        var window=new MainWindow(vm);PrepareOffscreen(window);var root=(FrameworkElement)window.Content;
        var images=new List<string>();
        try
        {
            window.Show();var path=Path.Combine(output,"eight-mode-matrix.mtproj");
            await new ProjectStore().SaveFileAsync(path,MatrixDynamicsFixture.Project(MatrixDynamicsFixture.Create(8)));
            Require(await vm.OpenProjectAsync(path),vm.ErrorMessage);vm.SelectedTab=7;vm.CommonMethod=vm.CommonMethods[2];
            await vm.FitMatrixDynamicsAsync();Require(vm.MatrixDynamicsModes.Count==8,vm.ErrorMessage);
            await Render("entry-wide",1200,820);
            var panel=Descendants(root).OfType<MatrixDynamicsPanel>().Single();
            await Render("parameters-wide",1200,820,panel);
            vm.ViewCommonRealResultCommand.Execute(null);
            var current=Descendants(root).OfType<CommonCurrentPanel>().Single();
            await Render("parameters-small",760,600,(FrameworkElement)current.FindName("Parameters"));
            ((TabControl)current.FindName("ResultTabs")).SelectedIndex=1;
            vm.CommonChannel=vm.CommonChannels[1];vm.CommonCurve="相位";
            await Render("cross-phase-small",760,600,(FrameworkElement)current.FindName("FitPlot"));
            vm.ExportMatrixDynamicsCommand.Execute(null);await Render("export-small",760,600);
            Require(await vm.ExportResultsAsync(Path.Combine(output,"参数.csv")),vm.ErrorMessage);
            var zip=Path.Combine(output,"model.zip");await new ModalTesting.Storage.Exports.ResultExportWriter().WriteFileAsync(zip,ModalTesting.Storage.Exports.ResultExport.Prepare(vm.CaptureProject(),new(ModalTesting.Storage.Exports.ExportSource.MatrixDynamics,ModalTesting.Storage.Exports.ExportContent.DynamicsPackage,ModalTesting.Storage.Exports.ExportFormat.Zip)));
            ZipFile.ExtractToDirectory(zip,Path.Combine(output,"model"));
            Require(await vm.SaveProjectAsync(path),vm.ErrorMessage);Require(await vm.OpenProjectAsync(path),vm.ErrorMessage);
            Require(vm.MatrixDynamicsModes.Count==8&&!vm.IsDirty,"Saved model not restored");
            Require(hardware.Calls==0,"Hardware used");Require(errors.Messages.Count==0,string.Join("\n",errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new
            {
                HardwareCalls=hardware.Calls,BindingErrors=errors.Messages,Modes=vm.MatrixDynamicsModes.Count,
                vm.MatrixDynamics!.RelativeError,vm.MatrixDynamics.ReciprocityError,vm.MatrixDynamics.NeedsReview,
                Parameters=vm.MatrixDynamicsModes,Screenshots=images,Reopened=true
            },new JsonSerializerOptions { WriteIndented=true }));
            Console.WriteLine("Matrix dynamics validation passed: "+output);
        }
        finally { window.DataContext=null;vm.DisposeSignals();window.Close();PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);PresentationTraceSources.DataBindingSource.Switch.Level=old; }
        async Task Render(string name,int width,int height,FrameworkElement? target=null)
        {
            window.Width=width;window.Height=height;root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);root.UpdateLayout();target?.BringIntoView();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);root.UpdateLayout();
            var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);image.Render(root);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
            var file=Path.Combine(output,name+".png");using var stream=File.Create(file);encoder.Save(stream);images.Add(file);
        }
    }
}
