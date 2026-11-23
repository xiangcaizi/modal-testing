using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.TestSupport;
using OxyPlot.Wpf;

internal static partial class Program
{
    private static async Task ValidateIepeDiagnosticsUi()
    {
        var directory = Path.GetFullPath(Path.Combine("artifacts/validation/iepe-diagnostics", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")));
        Directory.CreateDirectory(directory);
        var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        var provider = new IepeDiagnosticFixture(); var model = new MainWindowViewModel(provider);
        var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        var screenshots = new List<string>();
        try
        {
            await model.InitializeSignalWorkspaceAsync(Path.Combine(directory,"workspace.json"));
            await model.RefreshVoltageDevicesAsync(); model.ApplySignalSetup(IepeDiagnosticFixture.Setup(model.SignalCaptureSetup));
            model.SelectedTab = 9; await Layout(); Save("ready");
            var view = Descendants(root).OfType<SignalCaptureView>().Single();
            ((Expander)view.FindName("IepeDetails")).IsExpanded = true;
            await model.CheckIepeAsync(); await Layout(); Save("clean");
            Require(!model.HasError && model.IepeStatusText.Contains("上次检查未检出"), model.ErrorMessage);
            foreach (var state in new[] { IepeLineState.OpenCircuit, IepeLineState.ShortCircuit, IepeLineState.Unavailable })
            {
                provider.State = state; await model.CheckIepeAsync(); await Layout(); Save(state.ToString());
                Require(model.IepeStatusWarning && model.IepeDiagnostics!.Channels.All(c => c.State == state), "Diagnostic fault binding missing.");
            }
            await Layout(940,680); Save("unavailable-compact",940,680);
            Require(((PlotView)view.FindName("LivePlot")).ActualHeight >= 140, $"Diagnostic details collapsed the waveform: {((PlotView)view.FindName("LivePlot")).ActualHeight:F1} px; view {view.ActualHeight:F1} px.");
            var button=(Button)view.FindName("CheckIepe");
            Require(button.TransformToAncestor(root).Transform(new Point(button.ActualWidth,button.ActualHeight)).X<=940, "Check action is outside viewport.");
            provider.State=IepeLineState.NoFaultDetected; provider.DelayMilliseconds=3000;
            var pending=model.CheckIepeAsync(); await Layout(940,680); Save("checking-compact",940,680);
            Require(((Button)view.FindName("CancelIepe")).Visibility == Visibility.Visible && ((Button)view.FindName("CancelIepe")).ActualHeight > 0,"Cancellation action is hidden.");
            model.CancelIepeCheckCommand.Execute(null); await pending; await Layout(940,680); Save("cancelled-compact",940,680);
            Require(model.IepeStatusText.Contains("未完成诊断"),"Cancelled check retained clean label.");
            Require(errors.Messages.Count==0,string.Join(Environment.NewLine,errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory,"report.json"),JsonSerializer.Serialize(new
            {
                Source="Offline fixture, real WPF controls; no NI calls or user workspace",
                CleanAndFaultStates=true, Cancellation=true, CompactLayout=true, BindingErrors=errors.Messages, Screenshots=screenshots
            },new JsonSerializerOptions { WriteIndented=true }));
            Console.WriteLine(directory);
        }
        finally
        {
            window.DataContext=null; await model.FlushSignalWorkspaceAsync(); model.DisposeSignals(); model.NewProject(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);
        }
        async Task Layout(int width=1200,int height=820)
        {
            root.Measure(new Size(width,height)); root.Arrange(new Rect(0,0,width,height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        }
        void Save(string name,int width=1200,int height=820)
        {
            var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32); bitmap.Render(root);
            var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var path=Path.Combine(directory,name+".png"); using var file=File.Create(path); encoder.Save(file); screenshots.Add(path);
        }
    }
}
