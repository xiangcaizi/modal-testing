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
    private static async Task ValidateSharedRefinementUi()
    {
        var output = Path.GetFullPath("artifacts/validation/shared-refinement-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var oldLevel = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize };
        var root = (FrameworkElement)window.Content; var images = new List<string>();
        try
        {
            window.Show(); var items = NoisySharedFixture.Create(); var path = Path.Combine(output, "refined.mtproj");
            await new ProjectStore().SaveFileAsync(path, new(items, items[0].Definition.Id));
            Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); vm.UseSharedAdvanced = true; vm.SharedReferenceConfirmed = true; vm.SharedHighOrder = "20";
            await vm.ScanSharedAdvancedAsync(); vm.SuggestSharedAdvancedCommand.Execute(null); await vm.ReconstructSharedAdvancedAsync();
            Require(vm.AdvancedSharedModal?.Scan.Selected.Count == 4, vm.ErrorMessage);
            vm.SharedNoiseAssumptionsConfirmed = true; await vm.RefineSharedAsync(SharedRefinementWeighting.H1OutputNoise);
            Require(vm.AdvancedSharedModal?.Refinement is not null, vm.ErrorMessage);
            vm.SelectedTab = 7; await Render("initial", 1200, 820);
            var view = Descendants(root).OfType<AdvancedSharedPanel>().Single(); var panel = (Expander)view.FindName("RefinementPanel"); panel.IsExpanded = true;
            await Render("refinement-wide", 1200, 820, panel); await Render("refinement-small", 760, 600, panel);
            vm.SharedCurve = "相位"; vm.SetSharedCursor(145); await Render("refined-phase-small", 760, 600, (FrameworkElement)view.FindName("FitPlot"));
            vm.AnalysisVersionName = "噪声加权精修"; Require(vm.SaveAnalysisVersion(), vm.ErrorMessage);
            Require(await vm.SaveProjectAsync(path), vm.ErrorMessage); Require(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            Require(vm.AdvancedSharedModal?.Refinement is not null && vm.AnalysisVersions[0].Snapshot.AdvancedSharedModal?.Refinement is not null, "Refinement did not reopen");
            Require(hardware.Calls == 0, "Hardware used"); Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { HardwareCalls = hardware.Calls, BindingErrors = errors.Messages, Reopened = true, NamedVersionReopened = true, Screenshots = images }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Shared refinement UI validation passed: " + output);
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = oldLevel; }
        async Task Render(string name, int width, int height, FrameworkElement? target = null)
        {
            window.Width = width; window.Height = height; root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); target?.BringIntoView(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); var image = Path.Combine(output, name + ".png");
            using var stream = File.Create(image); encoder.Save(stream); images.Add(image);
        }
    }
}
