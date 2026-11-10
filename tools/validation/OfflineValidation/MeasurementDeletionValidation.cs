using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;

internal static partial class Program
{
    private static async Task ValidateMeasurementDeletion()
    {
        var output = Path.GetFullPath("artifacts/validation/measurement-deletion"); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var level = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var model = new MainWindowViewModel(hardware);
        var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        try
        {
            var first = model.CurrentMeasurement!.Id;
            model.AddMeasurement(); model.MeasurementSetup.Name = "新增测量项 · 删除验证"; Require(model.ApplyMeasurement(), model.ErrorMessage);
            foreach (var width in new[] { 1200, 900, 760 }) await Render("before-" + width, width, width == 1200 ? 820 : 680);
            string? prompt = null;
            Require(!model.DeleteCurrentMeasurement(text => { prompt = text; return false; }), "Cancel changed the project.");
            Require(model.Measurements.Count == 2, "Cancel removed a measurement.");
            Require(model.DeleteCurrentMeasurement(_ => true), "Confirmed deletion failed.");
            Require(model.Measurements.Count == 1 && model.CurrentMeasurement!.Id == first, "Deletion did not select its neighbor.");
            await Render("after-900", 900, 680);
            Require(model.DeleteCurrentMeasurement(_ => true), "Last measurement deletion failed.");
            Require(model.Measurements.Count == 1 && model.CurrentMeasurement!.Id != first, "Last deletion left a stale identity.");
            await Render("last-item-900", 900, 680);
            Require(errors.Messages.Count == 0 && hardware.Calls == 0, "Unexpected binding errors or hardware access.");
            var report = new { Passed = true, Version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3),
                CancellationPreserved = true, NeighborSelected = true, LastItemReplaced = true,
                Widths = new[] { 1200, 900, 760 }, Confirmation = prompt, HardwareCalls = hardware.Calls, BindingErrors = errors.Messages };
            await File.WriteAllTextAsync(Path.Combine(output, "validation.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine(JsonSerializer.Serialize(report));
        }
        finally
        {
            window.DataContext = null; model.NewProject(); model.DisposeSignals(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = level;
        }
        async Task Render(string name, int width, int height)
        {
            root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            var button = (Button)window.FindName("DeleteMeasurementButton");
            var selector = (ComboBox)window.FindName("MeasurementSelector");
            var position = button.TranslatePoint(new Point(), root);
            Require(button.Visibility == Visibility.Visible && ((FrameworkElement)window.FindName("MeasurementToolbar")).Visibility == Visibility.Visible &&
                button.IsEnabled && position.X >= 0 && position.X + button.ActualWidth <= width + .5,
                "Delete action is hidden or clipped.");
            Require(ReferenceEquals(selector.SelectedItem, model.SelectedMeasurement) && selector.Text == model.CurrentMeasurement!.Name,
                "Selector lost its displayed name.");
            var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); image.Render(root);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
            using var file = File.Create(Path.Combine(output, name + ".png")); png.Save(file);
        }
    }
}
