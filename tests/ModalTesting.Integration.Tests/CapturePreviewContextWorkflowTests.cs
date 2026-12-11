using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task FailedPreflightPreviewUsesRenamedAndAddedChannelsWithoutOpeningHardware() => OnDispatcher(async () =>
    {
        using var files = new Files(); var provider = new DeviceCapabilityFixture(); var probe = new CapturePreviewSpaceProbe { FailBeforeOpen = true };
        var vm = new MainWindowViewModel(provider, probe); await vm.RefreshVoltageDevicesAsync();
        var view = new SignalCaptureView { DataContext = vm };
        var window = new Window { Content = view, Width = 1000, Height = 400, Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false };
        try
        {
            window.Show(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var path = files.Path("not-created.mtsignal"); await vm.StartSignalRecordingAsync(path);
            Assert.False(File.Exists(path)); Assert.Equal(0, provider.OpenCalls); Assert.Null(vm.SignalLivePlot);
            var edit = vm.CreateSignalSetupEditor(); edit.AddChannel();
            for (var i = 0; i < edit.Channels.Count; i++) edit.Channels[i].Name = $"新通道 {i + 1}";
            ApplyCatalog(vm, edit); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            var expected = vm.SignalCaptureSetup.Channels.Select((c, i) => $"预览 {i + 1} · {c.Name}");
            Assert.Equal(expected, ((ComboBox)view.FindName("PreviewGroup")).Items.Cast<SignalChannelChoice>().Select(c => c.Label));
            probe.Recover(); Assert.True(await vm.SaveProjectAsync(files.Path("failed.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("failed.mtproj")), vm.ErrorMessage);
            Assert.Equal(expected, vm.SignalPreviewGroups.Select(c => c.Label)); Assert.Equal(0, provider.OpenCalls);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
    });

    [Theory][InlineData(false)][InlineData(true)]
    public Task PreviewLabelsFollowDisplayedSamplesOrCurrentEmptySetup(bool samples) => OnDispatcher(async () =>
    {
        using var files = new Files(); var probe = new CapturePreviewSpaceProbe { FailAfterPreflight = !samples }; var vm = FixtureHardware.CreateModel(spaceProbe: probe);
        var recorded = ConfigureChannels(vm, 4); var view = new SignalCaptureView { DataContext = vm };
        var window = new Window { Content = view, Width = 1000, Height = 400, Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false };
        Task? capture = null;
        try
        {
            window.Show(); await Idle(); var path = files.Path("preview.mtsignal"); capture = vm.StartSignalRecordingAsync(path);
            if (samples) { await WaitForCapture(() => vm.SignalLivePlot is not null); vm.StopSignalOperation(); }
            await capture; Assert.Equal(samples, vm.SignalLivePlot is not null);
            var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            var edit = vm.CreateSignalSetupEditor(); while (edit.Channels.Count > 2) edit.RemoveChannel();
            for (var i = 0; i < edit.Channels.Count; i++) edit.Channels[i].Name = $"后续通道 {i + 1}";
            ApplyCatalog(vm, edit); var configured = vm.SignalCaptureSetup;
            await Idle();
            var selector = (ComboBox)view.FindName("PreviewGroup");
            var expected = (samples ? recorded : configured).Channels.Select(c => c.Name).ToArray();
            Assert.Equal(expected.Select((name, i) => $"预览 {i + 1} · {name}"), vm.SignalPreviewGroups.Select(c => c.Label));
            Assert.Equal(vm.SignalPreviewGroups.Select(c => c.Label), selector.Items.Cast<SignalChannelChoice>().Select(c => c.Label));
            selector.SelectedValue = expected.Length - 1; await Idle();
            Assert.Equal(expected.Length - 1, vm.SelectedSignalPreviewGroup);
            if (samples) Assert.Equal(expected[^1], Assert.Single(vm.SignalLivePlot!.Series).Title);
            // Resizing groups must keep the first previously visible channel within the new group.
            window.Height = 1000; await Idle();
            Assert.Equal(vm.SelectedSignalPreviewGroup, selector.SelectedValue);
            if (samples) Assert.Contains(vm.SignalLivePlot!.Series, s => s.Title == expected[^1]);
            window.Height = 400; await Idle();
            Assert.Equal(vm.SelectedSignalPreviewGroup, selector.SelectedValue);
            probe.Recover(); Assert.True(await vm.SaveProjectAsync(files.Path("preview.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("preview.mtproj")), vm.ErrorMessage);
            await Idle();
            Assert.Null(vm.SignalLivePlot);
            Assert.Equal(configured.Channels.Select((c, i) => $"预览 {i + 1} · {c.Name}"), vm.SignalPreviewGroups.Select(c => c.Label));
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
        }
        finally { vm.StopSignalOperation(); if (capture is not null) await capture; view.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });
}
