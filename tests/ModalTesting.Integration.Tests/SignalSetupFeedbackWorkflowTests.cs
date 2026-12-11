using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData("name")][InlineData("input")][InlineData("calibration")]
    public Task ChannelSetupApplyErrorTracksRemainingProblemsAndClearsAfterCorrection(string field) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = FixtureHardware.CreateModel(); var configured = ConfigureSensors(vm);
        var editor = vm.CreateSignalSetupEditor(); var channel = editor.Channels[0];
        var originalName = channel.Name; var originalInput = channel.PhysicalChannel; var sensitivity = channel.Calibration.SensitivityText;
        var window = new SignalSetupWindow(editor) { Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        try
        {
            window.Show(); await Idle();
            switch (field)
            {
                case "name": channel.Name = ""; break;
                case "input": channel.PhysicalChannel = editor.Channels[1].PhysicalChannel; break;
                case "calibration": channel.Calibration.SensitivityText = ""; break;
            }
            var message = (TextBlock)window.FindName("ValidationMessage");
            Assert.Empty(message.Text);
            ((Button)window.FindName("ApplyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle();
            Assert.NotEmpty(message.Text); Assert.Same(channel, editor.SelectedChannel);
            Assert.DoesNotContain(SortChildren((DataGrid)window.FindName("ChannelGrid")),
                element => Validation.GetHasError(element) && Validation.GetErrorTemplate(element) is not null);
            var invalidControl = (FrameworkElement)window.FindName(field switch { "name" => "ChannelName", "input" => "PhysicalInput", _ => "SensitivityValue" });
            Assert.True(Validation.GetHasError(invalidControl));
            Assert.Equal(configured.Channels, vm.SignalCaptureSetup.Channels); Assert.Null(window.Result);
            // A second unresolved field must remain visible after the first problem is corrected.
            editor.Channels[1].Name = "";
            switch (field)
            {
                case "name": ((TextBox)window.FindName("ChannelName")).Text = originalName; break;
                case "input": ((ComboBox)window.FindName("PhysicalInput")).SelectedItem = originalInput; break;
                case "calibration": ((TextBox)window.FindName("SensitivityValue")).Text = sensitivity; break;
            }
            await Idle(); Assert.False(channel.HasErrors); Assert.NotEmpty(message.Text);
            Assert.DoesNotContain("物理输入重复", message.Text);
            Assert.StartsWith("通道 2：", message.Text);
            editor.SelectedChannel = editor.Channels[1]; await Idle();
            ((TextBox)window.FindName("ChannelName")).Text = configured.Channels[1].Name; await Idle();
            Assert.All(editor.Channels, c => Assert.False(c.HasErrors)); Assert.Empty(message.Text);
            Assert.Equal(configured.Channels, vm.SignalCaptureSetup.Channels);
            // Applying and reopening the corrected snapshot uses the same path as the dialog result.
            ApplyCatalog(vm, editor); Assert.True(await vm.SaveProjectAsync(files.Path("corrected.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("corrected.mtproj")), vm.ErrorMessage);
            Assert.Equal(configured.Channels, vm.SignalCaptureSetup.Channels);
        }
        finally { window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });

    [Fact]
    public Task ClosingInvalidChannelSetupStopsFeedbackWithoutApplyingTheDraft() => OnDispatcher(async () =>
    {
        var vm = FixtureHardware.CreateModel(); var configured = ConfigureSensors(vm); var editor = vm.CreateSignalSetupEditor();
        var window = new SignalSetupWindow(editor) { Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        try
        {
            window.Show(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            editor.SelectedChannel.Name = "";
            ((Button)window.FindName("ApplyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var message = (TextBlock)window.FindName("ValidationMessage"); var previous = message.Text;
            Assert.StartsWith("通道 1：", previous);
            window.Close(); editor.Channels[0].Name = "取消后的草稿修改";
            Assert.Equal(previous, message.Text); Assert.Null(window.Result);
            Assert.Equal(configured.Channels, vm.SignalCaptureSetup.Channels);
        }
        finally { window.Close(); vm.DisposeSignals(); }
    });
}
