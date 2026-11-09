using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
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
    private static async Task ValidateSignalCalibration()
    {
        var directory = Path.GetFullPath("artifacts/validation/signal-calibration"); Directory.CreateDirectory(directory);
        var recording = Path.Combine(directory, "analytical-voltage.mtsignal");
        if (File.Exists(recording)) File.Delete(recording);
        using (var source = new DemoSignalSource(4096, false, 8192))
        await using (var writer = await SignalFileWriter.CreateAsync(recording, source.Header))
        {
            await foreach (var block in source.ReadAsync()) await writer.AppendAsync(block);
            await writer.CompleteAsync(new(8192, DateTimeOffset.UtcNow, SignalCompletion.SourceEnded, "Analytical sensitivity validation; no sensor attached"));
        }
        var original = SHA256.HashData(await File.ReadAllBytesAsync(recording));
        var bindings = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(bindings);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var model = new MainWindowViewModel(); var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        var captures = new List<string>(); var values = new List<object>();
        try
        {
            Require(await model.OpenSignalAsync(recording), model.ErrorMessage); await Layout();
            var view = Descendants(root).OfType<SignalAnalysisView>().Single();
            var expander = (Expander)view.FindName("CalibrationExpander"); expander.IsExpanded = true;
            var sensor = (ComboBox)view.FindName("SensorTypeSelector"); var sensitivity = (TextBox)view.FindName("SensitivityValue");
            var inputUnit = (ComboBox)view.FindName("SensitivityUnitSelector"); var outputUnit = (ComboBox)view.FindName("OutputUnitSelector");
            var channels = (ComboBox)view.FindName("ChannelSelector"); var tabs = (TabControl)view.FindName("ResultTabs");
            await Layout(); Save("voltage-default");
            sensor.SelectedItem = model.SignalCalibration!.SensorTypes.Single(c => c.Kind == SignalSensorKind.Force);
            await Layout(); sensitivity.BringIntoView(); await Layout(); Save("missing-sensitivity");
            Require(inputUnit.SelectedIndex >= 0 && !Equals(inputUnit.SelectionBoxItem, ""), "Selected sensitivity unit has a blank display.");
            Require(Validation.GetHasError(sensitivity), "Missing sensitivity has no inline validation.");
            sensitivity.Text = "10"; await Dispatcher.Yield(DispatcherPriority.DataBind);
            await model.AnalyzeSignalAsync(); Require(!model.HasError && model.SignalResult is not null, model.ErrorMessage);
            Require(Math.Abs(model.SignalResult!.Spectrum[128].FftPeakAmplitude - 100) < 1e-8, "Wrong force amplitude.");
            values.Add(new { Kind = "Force", Sensitivity = "10 mV/N", Peak = model.SignalResult.Spectrum[128].FftPeakAmplitude, Unit = "N" });
            await Layout(); Save("force-newtons");

            channels.SelectedIndex = 1; await Layout();
            Require(model.SignalCalibration!.Snapshot().Kind == SignalSensorKind.Voltage, "Channel 1 settings leaked into channel 2.");
            sensor.SelectedItem = model.SignalCalibration.SensorTypes.Single(c => c.Kind == SignalSensorKind.Acceleration);
            await Dispatcher.Yield(DispatcherPriority.DataBind); sensitivity.Text = "100";
            await Dispatcher.Yield(DispatcherPriority.DataBind); await model.AnalyzeSignalAsync();
            Require(!model.HasError && Math.Abs(model.SignalResult!.Spectrum[128].FftPeakAmplitude - 58.8399) < 1e-8, model.ErrorMessage);
            Require(inputUnit.SelectedItem is SignalSensitivityChoice { Label: "mV/g" } && outputUnit.SelectedItem is SignalOutputChoice { Label: "m/s²" }, "Visible units are incorrect.");
            Require(inputUnit.SelectedIndex >= 0 && outputUnit.SelectedIndex >= 0 && !Equals(inputUnit.SelectionBoxItem, "") && !Equals(outputUnit.SelectionBoxItem, ""), "Visible unit labels are blank.");
            values.Add(new { Kind = "Acceleration", Sensitivity = "100 mV/g", Peak = model.SignalResult!.Spectrum[128].FftPeakAmplitude, Unit = "m/s²" });
            tabs.SelectedIndex = 1; await Layout(); sensitivity.BringIntoView(); await Layout(); Save("acceleration-si-statistics");
            await Layout(940, 680); Save("acceleration-compact", 940, 680);
            var settingsScroll = (ScrollViewer)view.FindName("SignalSettingsScroll"); settingsScroll.ScrollToVerticalOffset(165);
            await Layout(940, 680); Save("acceleration-settings-compact", 940, 680);
            Require(inputUnit.ActualWidth >= 100 && inputUnit.SelectedItem is not null, "Sensitivity unit field is not readable.");
            settingsScroll.ScrollToTop();
            outputUnit.SelectedItem = model.SignalCalibration.OutputUnits.Single(u => u.Unit == SignalOutputUnit.G);
            await Dispatcher.Yield(DispatcherPriority.DataBind); Require(model.SignalResult is null && !model.CanExportSignal, "Unit edits left a stale result.");
            await model.AnalyzeSignalAsync(); Require(Math.Abs(model.SignalResult!.Spectrum[128].FftPeakAmplitude - 6) < 1e-8, "Wrong g amplitude.");
            Require(Math.Abs(model.SignalResult.Spectrum.Sum(p => p.PowerDensity) - 18) < 1e-8, "PSD was not scaled quadratically.");
            values.Add(new { Kind = "Acceleration", Sensitivity = "100 mV/g", Peak = model.SignalResult.Spectrum[128].FftPeakAmplitude, Unit = "g", IntegratedPsd = model.SignalResult.Spectrum.Sum(p => p.PowerDensity) });
            model.SignalCurve = model.SignalCurves[2]; tabs.SelectedIndex = 0;
            await Layout(1440, 960); Save("acceleration-g-psd", 1440, 960);
            var recipe = Path.Combine(directory, "two-channel-sensitivity.json");
            await model.SaveSignalOutputAsync(recipe, "recipe"); await model.SaveSignalOutputAsync(Path.Combine(directory, "acceleration-spectrum.csv"), "spectrum");
            await model.SaveSignalOutputAsync(Path.Combine(directory, "acceleration-time.csv"), "time");
            channels.SelectedIndex = 0; await Layout(); Require(sensitivity.Text == "10", "Switching channels lost the force sensitivity.");
            await model.OpenSignalRecipeAsync(recipe); await model.AnalyzeSignalAsync(); await Layout(); Save("recipe-restored");
            Require(model.SelectedSignalChannel == 1 && model.SignalResult!.Options.Calibrations!.ForChannel(0).Sensitivity == 10, "Recipe lost a channel configuration.");
            var legacy = JsonNode.Parse(await File.ReadAllTextAsync(recipe))!; legacy["version"] = 1; legacy["options"]!.AsObject().Remove("calibrations");
            var legacyPath = Path.Combine(directory, "legacy-voltage.json"); await File.WriteAllTextAsync(legacyPath, legacy.ToJsonString());
            await model.OpenSignalRecipeAsync(legacyPath); await model.AnalyzeSignalAsync();
            Require(model.SignalCalibration!.Snapshot() == SignalCalibration.Voltage && Math.Abs(model.SignalResult!.Spectrum[128].FftPeakAmplitude - .6) < 1e-10, "Legacy recipe inherited a physical unit.");
            await Layout(); Save("legacy-voltage-restored");
            var after = SHA256.HashData(await File.ReadAllBytesAsync(recording)); Require(original.SequenceEqual(after), "Raw record was modified.");
            Require(bindings.Messages.Count == 0, string.Join(Environment.NewLine, bindings.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new
            {
                Source = "Analytical voltage simulation, not sensor calibration", Results = values, PerChannelSettings = true,
                Version2Roundtrip = true, Version1VoltageCompatibility = true, OriginalHashUnchanged = true,
                InvalidInputBlocked = true, BindingErrors = bindings.Messages, Screenshots = captures
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal sensitivity conversions, units, recipes and WPF validation passed: " + directory);
        }
        finally
        {
            window.DataContext = null; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); model.DisposeSignals(); model.NewProject(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(bindings);
        }
        async Task Layout(int width = 1200, int height = 820)
        {
            root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        }
        void Save(string name, int width = 1200, int height = 820)
        {
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var path = Path.Combine(directory, name + ".png"); using var file = File.Create(path); encoder.Save(file); captures.Add(path);
        }
    }
}
