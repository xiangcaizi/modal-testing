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
using OxyPlot.Series;

internal static partial class Program
{
    private static async Task ValidateSignalMultichannel()
    {
        var directory = Path.GetFullPath("artifacts/validation/signal-multichannel/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(directory);
        var bindings = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(bindings);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var model = new MainWindowViewModel { UseSignalDemo = true, VoltageRate = "4096" };
        var window = new MainWindow(model); var main = (FrameworkElement)window.Content;
        var screenshots = new List<string>(); Task? recording = null;
        try
        {
            foreach (var count in new[] { 1, 4, 16 })
            {
                var editor = model.CreateSignalSetupEditor(); var dialog = new SignalSetupWindow(editor);
                var root = (FrameworkElement)dialog.Content;
                try
                {
                    await Draw(root, $"before-{count}", 660, 660);
                    void Click(string label) => Descendants(root).OfType<Button>().Single(b => Equals(b.Content, label)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    while (editor.Channels.Count < count) Click("添加通道");
                    while (editor.Channels.Count > count) Click("移除通道");
                    await Dispatcher.Yield(DispatcherPriority.DataBind);
                    editor.SelectedChannel = editor.Channels[^1];
                    var selected = editor.SelectedChannel;
                    selected.Name = $"响应 {count} · 测点 P{count}";
                    selected.SensorName = $"加速度计 {count}";
                    selected.Calibration.SensorType = selected.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Acceleration);
                    selected.Calibration.SensitivityText = "100";
                    selected.Calibration.OutputUnit = SignalOutputUnit.G;
                    for (var i = 1; i < count; i++) Click("上移");
                    await Draw(root, $"configured-{count}", 660, 660);
                    Require(ReferenceEquals(editor.Channels[0], selected), "Reorder split a sensor binding.");
                    Require(ReferenceEquals(((ComboBox)dialog.FindName("ChannelSelector")).SelectedItem, selected), "Selection lost after reorder.");
                    Require(Equals(((ComboBox)dialog.FindName("PhysicalInput")).SelectedItem, selected.PhysicalChannel), "Physical input UI did not follow selection.");
                    if (count > 1)
                    {
                        var physical = selected.PhysicalChannel; selected.PhysicalChannel = editor.Channels[1].PhysicalChannel;
                        ((Button)dialog.FindName("ApplyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Require(((TextBlock)dialog.FindName("ValidationMessage")).Text.Contains("重复"), "Duplicate physical input was accepted.");
                        await Draw(root, "duplicate-input-" + count, 540, 440);
                        selected.PhysicalChannel = physical;
                    }
                    Require(model.ApplySignalSetup(editor.Snapshot()), "Setup not applied.");
                    Require(await model.SaveProjectAsync(Path.Combine(directory, $"channels-{count}.mtproj")), model.ErrorMessage);
                }
                finally { dialog.DataContext = null; dialog.Close(); }
                recording = model.StartSignalRecordingAsync(Path.Combine(directory, $"channels-{count}.mtsignal"));
                await Task.Delay(1700);
                Require(!model.HasError && model.IsSignalRecording, model.ErrorMessage);
                await Draw(main, $"live-{count}", 1200, 820);
                Require(model.SignalLivePlot?.Series.Count == Math.Min(4, count), "Incorrect live preview channel count.");
                if (count == 16)
                {
                    var capture = Descendants(main).OfType<SignalCaptureView>().Single();
                    var groups = (ComboBox)capture.FindName("PreviewGroup"); groups.SelectedIndex = 3;
                    await Draw(main, "live-16-last-group-compact", 1000, 700);
                    Require(model.SelectedSignalPreviewGroup == 3, "Group selector did not update.");
                    Require(model.SignalLivePlot!.Series.Cast<LineSeries>().First().Title == model.SignalCaptureSetup.Channels[12].Name, "Wrong channels in selected preview group.");
                    model.SplitSignalChannels = false;
                    await Draw(main, "live-16-last-group-overlay", 1000, 700);
                    model.SplitSignalChannels = true;
                }
                model.StopSignalOperation(); await recording; recording = null;
                Require(!model.HasError, model.ErrorMessage);
                Require(model.SignalChannels.Count == count, "Not all recorded channels reopened.");
                model.SelectedSignalChannel = count - 1; model.SignalSegmentLength = "4096";
                await model.AnalyzeSignalAsync(); Require(model.SignalResult is not null, model.ErrorMessage);
                await Draw(main, $"analysis-{count}-last-channel", 1200, 820);
            }
            Require(bindings.Messages.Count == 0, string.Join(Environment.NewLine, bindings.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new
            { Source = "Analytical simulation; no hardware", Screenshots = screenshots, BindingErrors = bindings.Messages,
                ChannelCounts = new[] { 1, 4, 16 }, ReorderedBindingsVerified = true, DuplicateInputBlocked = true,
                LivePreviewGroupsVerified = true, AllChannelsReopened = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Multichannel WPF validation passed: " + directory);
        }
        finally
        {
            model.StopSignalOperation(); if (recording is not null) await recording;
            window.DataContext = null; model.DisposeSignals(); model.NewProject(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(bindings);
        }
        async Task Draw(FrameworkElement element, string name, int width, int height)
        {
            element.Measure(new Size(width, height)); element.Arrange(new Rect(0, 0, width, height)); element.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); element.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(element);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var path = Path.Combine(directory, name + ".png"); using var file = File.Create(path); encoder.Save(file); screenshots.Add(path);
        }
    }
}
