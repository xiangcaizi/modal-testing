using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

internal static partial class Program
{
    private static async Task ValidateSensorCatalog()
    {
        var directory = Path.GetFullPath("artifacts/validation/sensor-catalog/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(directory);
        var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var model = new MainWindowViewModel { UseSignalDemo = true }; var editor = model.CreateSignalSetupEditor();
        var dialog = new SignalSetupWindow(editor); var root = (FrameworkElement)dialog.Content; var screenshots = new List<string>();
        try
        {
            var first = editor.Channels[0]; first.Name = "力参考"; first.Point = "P0"; first.Role = SignalChannelRole.Reference;
            first.Calibration.SensorType = first.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Force); first.SensorName = "演示力锤"; first.Calibration.SensitivityText = "10";
            var second = editor.Channels[1]; second.Name = "三轴 X"; second.Component = "X"; second.Point = "P1";
            second.Calibration.SensorType = second.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Acceleration); second.SensorName = "演示三轴计"; second.Calibration.SensitivityText = "100";
            foreach(var axis in new[] { "Y", "Z" })
            {
                editor.AddChannel(); editor.SelectedComponentId = second.ComponentId; editor.AddSensorComponent();
                editor.SelectedChannel.Component = axis; editor.SelectedChannel.Name = "三轴 " + axis; editor.SelectedChannel.Point = "P1";
                editor.SelectedChannel.Calibration.SensitivityText = axis == "Y" ? "110" : "120";
            }
            editor.SelectedChannel = editor.Channels[0]; await Draw("overview-wide", 1100, 780);
            editor.Channels[3].PhysicalChannel = editor.Channels[1].PhysicalChannel;
            ((Button)dialog.FindName("ApplyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(editor.SelectedChannel == editor.Channels[1] && ((TextBlock)dialog.FindName("ValidationMessage")).Text.Contains("重复"), "Problem channel was not selected.");
            await Draw("duplicate-input", 1100, 780); editor.Channels[3].PhysicalChannel = "demo/3";
            ((TextBlock)dialog.FindName("ValidationMessage")).Text = "";
            editor.SelectedChannel = editor.Channels[3]; ((TabControl)dialog.FindName("DetailTabs")).SelectedIndex = 1;
            await Dispatcher.Yield(DispatcherPriority.DataBind);
            var selector = (ComboBox)dialog.FindName("SensorCatalogSelector"); selector.SelectedValue = first.ComponentId;
            await Dispatcher.Yield(DispatcherPriority.DataBind);
            Require(editor.CanMoveSensor && ((Button)dialog.FindName("MoveCatalogSensor")).IsEnabled, "Catalog selection did not enable the explicit move.");
            await Draw("catalog-selection", 1100, 780);
            ((Button)dialog.FindName("MoveCatalogSensor")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(!first.Calibration.UsesSensitivity && editor.Channels[3].SensorId != first.SensorId, "Source channel was not detached.");
            Require(editor.SnapshotCatalog().Components.Count == 4, "Displaced component disappeared.");
            await Draw("moved-binding", 1100, 780);
            editor.RemoveChannel(); Require(editor.SnapshotCatalog().Components.Count == 4, "Removing channel removed a sensor.");
            editor.AddChannel(); ((TabControl)dialog.FindName("DetailTabs")).SelectedIndex = 1;
            await Dispatcher.Yield(DispatcherPriority.DataBind);
            var force = editor.SensorChoices.Single(c => c.Sensor.Name == "演示力锤"); selector.SelectedValue = force.ComponentId;
            await Dispatcher.Yield(DispatcherPriority.DataBind); Require(editor.CanBindSensor, "Unbound sensor could not be reused.");
            ((Button)dialog.FindName("BindCatalogSensor")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Draw("reused-after-remove", 1100, 780); await Draw("compact-overview", 680, 700);
            ((TabControl)dialog.FindName("DetailTabs")).SelectedIndex = 1; await Draw("compact-catalog", 680, 700);
            Require(model.ApplySignalSetup(editor.Snapshot(), editor.SnapshotCatalog()), "Apply failed.");
            var path = Path.Combine(directory, "传感器工程.mtproj"); Require(await model.SaveProjectAsync(path), model.ErrorMessage);
            var copy = Path.Combine(directory, "另存副本.mtproj"); Require(await model.SaveProjectAsync(copy), model.ErrorMessage);
            var catalog = model.SignalSensors; model.NewProject(); Require(await model.OpenProjectAsync(copy), model.ErrorMessage);
            Require(catalog.Components.SequenceEqual(model.SignalSensors.Components), "Catalog did not survive Save As/reopen.");
            Require(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new { Screenshots = screenshots, BindingErrors = errors.Messages,
                Source = "Actual offscreen WPF; no hardware", ThreeAxisIdentity = true, MoveAndReuse = true, RemovedChannelKeepsSensor = true, SaveAsReopened = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Sensor catalog WPF validation passed: " + directory);
        }
        finally { dialog.DataContext = null; dialog.Close(); model.DisposeSignals(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); }
        async Task Draw(string name, int width, int height)
        {
            root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            var grid = (DataGrid)dialog.FindName("ChannelGrid");
            if (grid.ItemContainerGenerator.ContainerFromItem(editor.SelectedChannel) is DataGridRow row)
            {
                Require(row.ActualHeight >= 54, "Realized multiline channel row is clipped.");
                var selectedPosition = row.TransformToAncestor(grid).Transform(new Point());
                Require(selectedPosition.Y >= 0 && selectedPosition.Y + row.ActualHeight <= grid.ActualHeight + 1,
                    $"Selected channel is outside the table in {name}: Y={selectedPosition.Y}, row={row.ActualHeight}, grid={grid.ActualHeight}.");
            }
            else throw new InvalidOperationException("Selected channel row was not realized.");
            var apply = (Button)dialog.FindName("ApplyButton"); var position = apply.TransformToAncestor(root).Transform(new Point());
            Require(position.Y >= 0 && position.Y + apply.ActualHeight <= height, "Apply button is outside the window.");
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); var file = Path.Combine(directory, name + ".png");
            using var output = File.Create(file); encoder.Save(output); screenshots.Add(file);
        }
    }
}
