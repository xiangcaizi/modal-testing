using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Acquisition;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

// Run from the repository root. Renders actual WPF controls offscreen; never closes or operates user windows.
internal static class Program
{
    [STAThread]
    public static void Main()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            try
            {
                Directory.CreateDirectory("artifacts/validation/assistant"); var report = new List<object>();
                foreach (var file in new[] { "overlapping-modes.frf", "joint-noisy.frf", "joint-four.frf" })
                {
                    var vm = new MainWindowViewModel(); await vm.ImportAsync(Path.GetFullPath("data/fixtures/synthetic/" + file), _ => null);
                    vm.MultiSeeds = ""; await vm.AssistMultiModeAsync(); await SaveVerifyAndRender(vm, file, report);
                }
                var simulation = new MainWindowViewModel(); simulation.SelectedScenario = simulation.Scenarios.Single(s => s.Kind == SimulationScenario.TwoModes);
                simulation.Setup.SampleRate = "16384"; simulation.Setup.SampleCount = "32768";
                await simulation.CaptureSimulationAsync(false); simulation.AcceptImpactCommand.Execute(null);
                await simulation.CaptureSimulationAsync(false); simulation.AcceptImpactCommand.Execute(null); await simulation.ComputeSpectraAsync();
                simulation.MultiSource = simulation.MultiSources[1]; simulation.MultiMinimum = "90"; simulation.MultiMaximum = "210";
                simulation.MultiSeeds = ""; await simulation.AssistMultiModeAsync(); await SaveVerifyAndRender(simulation, "time-domain", report);
                var close = new MainWindowViewModel(); await close.ImportAsync(Path.GetFullPath("data/fixtures/synthetic/joint-close.frf"), _ => null);
                await close.AssistMultiModeAsync();
                if (!close.HasError || close.MultiMode is not null) throw new InvalidOperationException("Unresolved peak unexpectedly accepted.");
                report.Add(new { Sample = "joint-close.frf", ExpectedRefusal = close.ErrorMessage });
                await File.WriteAllTextAsync("artifacts/validation/assistant/report.json", JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
                Console.WriteLine("Offline workflow and WPF rendering completed: artifacts/validation/assistant/"); app.Shutdown(0);
            }
            catch (Exception error) { Console.Error.WriteLine(error); app.Shutdown(1); }
        };
        app.Run();
    }

    private static async Task SaveVerifyAndRender(MainWindowViewModel vm, string name, List<object> report)
    {
        if (vm.HasError || vm.MultiMode?.Assessment is null) throw new InvalidOperationException(vm.ErrorMessage);
        var path = Path.GetFullPath($"artifacts/validation/assistant/{name}.mtproj");
        if (!await vm.SaveProjectAsync(path)) throw new InvalidOperationException(vm.ErrorMessage);
        var restored = new MainWindowViewModel();
        if (!await restored.OpenProjectAsync(path)) throw new InvalidOperationException(restored.ErrorMessage);
        if (!vm.MultiMode.Fit.Modes.SequenceEqual(restored.MultiMode!.Fit.Modes) ||
            !vm.MultiMode.Assessment.Metrics.SequenceEqual(restored.MultiMode.Assessment!.Metrics)) throw new InvalidOperationException("Save/reopen mismatch.");
        report.Add(new { Sample = name, Seeds = vm.MultiMode.Fit.InitialFrequencies, Modes = vm.MultiMode.Fit.Modes,
            ErrorPercent = vm.MultiMode.Fit.RelativeErrorPercent, vm.MultiMode.Assessment.IsStable, Checks = vm.MultiMode.Assessment.Metrics,
            Warnings = vm.MultiQuality, SaveReopenVerified = true });
        await Render(restored, name + "-top.png", 1200, 1000, 0);
        await Render(restored, name + "-checks.png", 940, 680, 430);
    }

    private static async Task Render(MainWindowViewModel model, string filename, int width, int height, double scroll)
    {
        model.SelectedTab = 6; var window = new MainWindow { DataContext = model }; var root = (FrameworkElement)window.Content;
        root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var view = Descendants(root).OfType<MultiModeView>().Single(); ((ScrollViewer)view.Content).ScrollToVerticalOffset(scroll);
        root.UpdateLayout(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var background = new DrawingVisual(); using (var d = background.RenderOpen()) d.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(background); bitmap.Render(root);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(Path.Combine("artifacts/validation/assistant", filename)); encoder.Save(output);
        window.DataContext = null; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i); yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }
}
