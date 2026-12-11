using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

internal static partial class Program
{
    private static async Task ValidateChannelErrorFocus(string output, List<string> screenshots)
    {
        foreach (var field in new[] { "Point", "SensorModel", "SensorSerial", "Sensitivity" })
        foreach (var width in new[] { 1200, 760 })
        {
            var editor = new SignalSetupEditorModel(SignalSetup.VoltagePair(), ["fixture/ai0", "fixture/ai1"],
                deviceStatus: "离线界面检查 · 非实测", inputRangeVolts: 5);
            var channel = editor.Channels[0]; channel.Name = "力锤"; channel.SensorName = "测试力锤";
            channel.Calibration.SensorType = channel.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Force);
            channel.Calibration.SensitivityText = "10";
            switch (field)
            {
                case "Point": channel.Point = "P1\t"; break;
                case "SensorModel": channel.SensorModel = "PCB\t"; break;
                case "SensorSerial": channel.SensorSerial = "123\t"; break;
                case "Sensitivity": channel.Calibration.SensitivityText = ""; break;
            }
            editor.SelectedChannel = editor.Channels[1];
            var window = new SignalSetupWindow(editor); PrepareOffscreen(window);
            try
            {
                var height = width == 760 ? 600 : 820; window.Width = width; window.Height = height;
                window.Show(); await Idle();
                ((TabControl)window.FindName("DetailTabs")).SelectedIndex = 1; await Idle();
                var apply = (Button)window.FindName("ApplyButton"); FocusManager.SetFocusedElement(window, apply);
                apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle();
                var target = (TextBox)window.FindName(field switch { "Point" => "ChannelPoint", "Sensitivity" => "SensitivityValue", _ => field });
                Require(ReferenceEquals(editor.SelectedChannel, channel) && ReferenceEquals(FocusManager.GetFocusedElement(window), target), "Apply focused the wrong channel field: " + field);
                Require(Validation.GetHasError(target), "Invalid field lost its error: " + field);
                Require(!Validation.GetHasError(Ancestor<StackPanel>(target)), "A field error marked the entire input group: " + field);
                var message = Validation.GetErrors(target).Single().ErrorContent.ToString();
                var inline = Descendants(Ancestor<StackPanel>(target)).OfType<TextBlock>().Single(t => t.Text == message);
                var viewport = Ancestor<ScrollViewer>(target);
                foreach (var element in new FrameworkElement[] { target, inline })
                {
                    var bounds = element.TransformToAncestor(viewport).TransformBounds(new Rect(element.RenderSize));
                    Require(element.IsVisible && bounds.Top >= 0 && bounds.Bottom <= viewport.ActualHeight, $"Error target clipped: {field}, {width}, {bounds}");
                }
                await Capture("field-error-" + field);
                target.Text = field == "Sensitivity" ? "10" : "已修正"; await Idle();
                Require(!Validation.GetHasError(target) && ((TextBlock)window.FindName("ValidationMessage")).Text.Length == 0, "Corrected field retained an error: " + field);
                Require(window.Result is null && editor.Snapshot().Channels.Count == 2, "Field correction applied or damaged the draft");
                if (field == "SensorSerial") await Capture("field-corrected");
                async Task Capture(string name)
                {
                    var path = Path.Combine(output, $"{name}-{width}.png");
                    await RenderVersionWindow(window, path, width, height); screenshots.Add(path);
                }
            }
            finally { window.Close(); }
            async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        }
        static T Ancestor<T>(DependencyObject item) where T : DependencyObject
        {
            for (var parent = VisualTreeHelper.GetParent(item); parent is not null; parent = VisualTreeHelper.GetParent(parent))
                if (parent is T found) return found;
            throw new InvalidOperationException("Missing field container: " + typeof(T).Name);
        }
    }
}
