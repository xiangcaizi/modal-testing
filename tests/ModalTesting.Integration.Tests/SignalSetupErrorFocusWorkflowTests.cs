using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    public static IEnumerable<object[]> ChannelErrorFocusCases()
    {
        foreach (var (field, label) in new[] { ("Name", "通道名称"), ("Point", "通道测点"), ("SensorName", "传感器名称"),
            ("Component", "传感器分量"), ("SensorModel", "传感器型号"), ("SensorSerial", "传感器序列号"), ("Sensitivity", "采集传感器灵敏度") })
        foreach (var width in new[] { 760, 1200 }) yield return [field, label, width];
    }
    [Theory][MemberData(nameof(ChannelErrorFocusCases))]
    public Task ApplyingInvalidChannelFromAnotherChannelLocatesTheActualField(string field, string label, int width) => OnDispatcher(async () =>
    {
        using var files = new Files();
        var vm = FixtureHardware.CreateModel(); var configured = ConfigureSensors(vm); var editor = vm.CreateSignalSetupEditor();
        var invalid = editor.Channels[0]; editor.SelectedChannel = editor.Channels[1]; editor.DetachSensor();
        var window = new SignalSetupWindow(editor) { Left = -10000, Top = -10000, Width = width, Height = width == 760 ? 600 : 820,
            ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        try
        {
            window.Show(); await Idle();
            switch (field)
            {
                case "Name": invalid.Name = ""; break;
                case "Point": invalid.Point = "P1\t"; break;
                case "SensorName": invalid.SensorName = ""; break;
                case "Component": invalid.Component = ""; break;
                case "SensorModel": invalid.SensorModel = "PCB\t"; break;
                case "SensorSerial": invalid.SensorSerial = "123\t"; break;
                case "Sensitivity": invalid.Calibration.SensitivityText = ""; break;
            }
            var target = SortChildren(window).OfType<TextBox>().Single(c => AutomationProperties.GetName(c) == label);
            var apply = (Button)window.FindName("ApplyButton");
            if (width == 1200) ((TabControl)window.FindName("DetailTabs")).SelectedIndex = 1;
            await Idle();
            FocusManager.SetFocusedElement(window, apply);
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle();
            Assert.Same(invalid, editor.SelectedChannel); Assert.True(target.IsVisible);
            Assert.True(Validation.GetHasError(target));
            Assert.Same(target, FocusManager.GetFocusedElement(window));
            var viewport = Ancestor<ScrollViewer>(target)!;
            var bounds = target.TransformToAncestor(viewport).TransformBounds(new Rect(target.RenderSize));
            Assert.InRange(bounds.Top, 0, viewport.ActualHeight - target.ActualHeight);
            var message = Validation.GetErrors(target).Single().ErrorContent.ToString();
            var inline = Assert.Single(SortChildren(Ancestor<StackPanel>(target)!).OfType<TextBlock>(), b => b.Text == message);
            Assert.True(inline.IsVisible);
            var errorBounds = inline.TransformToAncestor(viewport).TransformBounds(new Rect(inline.RenderSize));
            Assert.InRange(errorBounds.Top, 0, viewport.ActualHeight - inline.ActualHeight);
            Assert.Equal(configured.Channels, vm.SignalCaptureSetup.Channels); Assert.Null(window.Result);
            target.Text = field == "Sensitivity" ? "10" : "已修正"; await Idle();
            Assert.False(Validation.GetHasError(target)); Assert.Empty(((TextBlock)window.FindName("ValidationMessage")).Text);
            var expected = editor.Snapshot(); ApplyCatalog(vm, editor);
            Assert.True(await vm.SaveProjectAsync(files.Path("corrected.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("corrected.mtproj")), vm.ErrorMessage);
            Assert.Equal(expected.Channels, vm.SignalCaptureSetup.Channels);
        }
        finally { window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        static T? Ancestor<T>(DependencyObject item) where T : DependencyObject
        {
            for (var parent = System.Windows.Media.VisualTreeHelper.GetParent(item); parent is not null; parent = System.Windows.Media.VisualTreeHelper.GetParent(parent))
                if (parent is T found) return found;
            return null;
        }
    });

    [Theory][InlineData("channel")][InlineData("tab")][InlineData("correct")][InlineData("close")]
    public Task PendingChannelErrorFocusDoesNotOverrideLaterActions(string action) => OnDispatcher(async () =>
    {
        var vm = FixtureHardware.CreateModel(); var configured = ConfigureSensors(vm); var editor = vm.CreateSignalSetupEditor();
        var invalid = editor.Channels[0]; invalid.Calibration.SensitivityText = "";
        editor.SelectedChannel = editor.Channels[1];
        var window = new SignalSetupWindow(editor) { Left = -10000, Top = -10000, ShowActivated = false,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        try
        {
            window.Show(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var apply = (Button)window.FindName("ApplyButton"); FocusManager.SetFocusedElement(window, apply);
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            switch (action)
            {
                case "channel": editor.SelectedChannel = editor.Channels[1]; break;
                case "tab": ((TabControl)window.FindName("DetailTabs")).SelectedIndex = 1; break;
                case "correct": invalid.Calibration.SensitivityText = "10"; break;
                case "close": window.Close(); break;
            }
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (action != "close") Assert.Same(apply, FocusManager.GetFocusedElement(window));
            Assert.Null(window.Result); Assert.Equal(configured.Channels, vm.SignalCaptureSetup.Channels);
        }
        finally { window.Close(); vm.DisposeSignals(); }
    });
}
