using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Acquisition.Signals;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;

internal static partial class Program
{
    private static async Task ValidateSignalSetup()
    {
        var directory = Path.GetFullPath("artifacts/validation/signal-setup/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(directory);
        var bindings = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(bindings);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var model = FixtureHardware.CreateModel(); var editor = model.CreateSignalSetupEditor();
        var dialog = new SignalSetupWindow(editor); var root = (FrameworkElement)dialog.Content;
        var window = new MainWindow(model); var screenshots = new List<string>();
        int? legacyVersion = null;
        try
        {
            var args = Environment.GetCommandLineArgs(); var legacyArg = Array.IndexOf(args, "--legacy-project");
            if (legacyArg >= 0)
            {
                var legacyPath = args[legacyArg + 1]; var before = SHA256.HashData(await File.ReadAllBytesAsync(legacyPath));
                var legacy = await new ModalTesting.Storage.Projects.ProjectStore().ReadFileWithVersionAsync(legacyPath);
                legacyVersion = legacy.Version;
                Require(legacy.Project.Measurements.Any(m => m.Data.SignalTransfer is not null), "Legacy fixture lacks H1 results.");
                var afterLegacy = SHA256.HashData(await File.ReadAllBytesAsync(legacyPath));
                Require(before.SequenceEqual(afterLegacy), "Legacy project changed.");
            }
            await Draw(root, "default-voltage", 660, 660);
            var sensor = (ComboBox)dialog.FindName("SensorTypeSelector");
            sensor.SelectedItem = editor.Channels[0].Calibration.SensorTypes.Single(c => c.Kind == SignalSensorKind.Force);
            ((TextBox)dialog.FindName("ChannelName")).Text = "力锤 · P1";
            ((TextBox)dialog.FindName("SensorName")).Text = "演示力锤";
            ((Button)dialog.FindName("ApplyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(((TextBlock)dialog.FindName("ValidationMessage")).Text.Length > 0, "Incomplete sensor was accepted.");
            await Draw(root, "missing-sensitivity", 660, 660);
            ((TextBox)dialog.FindName("SensitivityValue")).Text = "10";
            editor.Channels[0].Point = "P1"; editor.Channels[0].Role = SignalChannelRole.Reference;
            Require(((TextBlock)dialog.FindName("ValidationMessage")).Text.Length == 0, "Corrected sensitivity retained stale apply feedback.");
            await Draw(root, "force-configured", 660, 660);
            Require(((TextBox)dialog.FindName("SensitivityValue")).ActualWidth >= 180, "Sensitivity input clipped.");
            ((ComboBox)dialog.FindName("ChannelSelector")).SelectedIndex = 1;
            await Dispatcher.Yield(DispatcherPriority.DataBind);
            sensor.SelectedItem = editor.Channels[1].Calibration.SensorTypes.Single(c => c.Kind == SignalSensorKind.Acceleration);
            ((TextBox)dialog.FindName("ChannelName")).Text = "响应 · P2";
            ((TextBox)dialog.FindName("SensorName")).Text = "演示加速度计";
            ((TextBox)dialog.FindName("SensitivityValue")).Text = "100"; editor.Channels[1].Calibration.OutputUnit = SignalOutputUnit.G;
            await Draw(root, "acceleration-compact", 540, 440);
            var apply = (Button)dialog.FindName("ApplyButton"); var p = apply.TransformToAncestor(root).Transform(new Point());
            Require(p.Y >= 0 && p.Y + apply.ActualHeight <= root.ActualHeight, "Apply button is outside the dialog.");
            Descendants(root).OfType<ScrollViewer>().First(v => v.Content is StackPanel).ScrollToEnd();
            await Draw(root, "acceleration-compact-bottom", 540, 440);
            Require(model.ApplySignalSetup(editor.Snapshot()), "Configuration not applied.");
            Require(await model.SaveProjectAsync(Path.Combine(directory, "setup.mtproj")), model.ErrorMessage);
            var path = Path.Combine(directory, "configured.mtsignal");
            using (var source = new DemoSignalSource(4096, false, 8192))
            await using (var writer = await SignalFileWriter.CreateAsync(path, source.Header.WithSetup(model.SignalCaptureSetup)))
            {
                await foreach (var block in source.ReadAsync()) await writer.AppendAsync(block);
                await writer.CompleteAsync(new(8192, DateTimeOffset.UtcNow, SignalCompletion.SourceEnded, "Analytical fixture; no hardware"));
            }
            var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            Require(await model.OpenSignalAsync(path), model.ErrorMessage); await model.AnalyzeSignalAsync();
            Require(Math.Abs(model.SignalResult!.Spectrum[128].FftPeakAmplitude - 100) < 1e-8, "Capture calibration not applied.");
            var main = (FrameworkElement)window.Content; main.Measure(new Size(1200, 820)); main.Arrange(new Rect(0, 0, 1200, 820)); main.UpdateLayout();
            var view = Descendants(main).OfType<SignalAnalysisView>().Single(); ((Expander)view.FindName("CalibrationExpander")).IsExpanded = true;
            await Draw(main, "recorded-calibration", 1200, 820);
            model.SignalCalibration!.SensitivityText = "20"; Require(model.SignalResult is null, "Override retained stale result.");
            await Draw(main, "postprocessing-override", 1200, 820);
            model.UseRecordedSignalCalibration(); Require(model.SignalCalibration!.Snapshot().Sensitivity == 10, "Could not restore snapshot.");
            var after = SHA256.HashData(await File.ReadAllBytesAsync(path));
            Require(hash.SequenceEqual(after), "Original samples changed.");
            var powerEditor = new SignalSetupEditorModel(SignalSetup.VoltagePair(), ["Dev1/ai0", "Dev1/ai1"], iepeCurrentAmps: .0021);
            var powerDialog = new SignalSetupWindow(powerEditor);
            try
            {
                var powerRoot = (FrameworkElement)powerDialog.Content;
                await Draw(powerRoot, "iepe-default-off", 1100, 760);
                var excitation = (ComboBox)powerDialog.FindName("ExcitationSelector");
                excitation.SelectedValue = .0021;
                await Dispatcher.Yield(DispatcherPriority.DataBind);
                Require(powerEditor.Channels[0].ExcitationAmps == .0021 && powerEditor.Channels[0].Coupling == ModalTesting.Core.Acquisition.InputCoupling.AC, "Power choice did not select AC.");
                Require(powerEditor.Channels[1].ExcitationAmps == 0, "Power choice leaked to another channel.");
                await Draw(powerRoot, "iepe-enabled-wide", 1100, 760);
                await Draw(powerRoot, "iepe-enabled-compact", 540, 500);
                Require(((TabControl)powerDialog.FindName("DetailTabs")).ActualHeight >= 140, "Compact editor has no usable scroll area.");
                excitation.BringIntoView(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                await Draw(powerRoot, "iepe-enabled-compact-scrolled", 540, 500);
                Require(excitation.ActualWidth > 250, "Power input clipped.");
                powerEditor.Channels[0].Coupling = ModalTesting.Core.Acquisition.InputCoupling.DC;
                ((Button)powerDialog.FindName("ApplyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Require(((TextBlock)powerDialog.FindName("ValidationMessage")).Text.Contains("AC"), "DC with IEPE accepted.");
                await Draw(powerRoot, "iepe-invalid-coupling", 540, 500);
            }
            finally { powerDialog.DataContext = null; powerDialog.Close(); }
            Require(bindings.Messages.Count == 0, string.Join(Environment.NewLine, bindings.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new
            { Source = "Analytical simulation; no hardware", Screenshots = screenshots, BindingErrors = bindings.Messages,
                LegacyProjectVersion = legacyVersion, CalibrationDefaultsVerified = true, IepeDefaultsOff = true, IepeSelectsAc = true, IepePerChannel = true,
                InvalidInputBlocked = true, CompactApplyVisible = true, RawFileUnchanged = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal setup UI and snapshot validation passed: " + directory);
        }
        finally
        {
            dialog.DataContext = null; dialog.Close(); window.DataContext = null; model.DisposeSignals(); model.NewProject(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(bindings);
        }
        async Task Draw(FrameworkElement element, string name, int width, int height)
        {
            element.Measure(new Size(width, height)); element.Arrange(new Rect(0, 0, width, height)); element.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); element.UpdateLayout();
            var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); image.Render(element);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
            var file = Path.Combine(directory, name + ".png"); using var stream = File.Create(file); encoder.Save(stream); screenshots.Add(file);
        }
    }
}
