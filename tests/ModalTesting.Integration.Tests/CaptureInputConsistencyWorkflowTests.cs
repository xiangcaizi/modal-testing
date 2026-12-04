using System.Globalization;
using System.IO;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData("target", "", "敲击次数")] [InlineData("target", "0", "敲击次数")]
    [InlineData("length", "abc", "每段点数")] [InlineData("pre", "1.5", "预触发点数")]
    [InlineData("threshold", "10,0", "触发力")] [InlineData("tail", "0,05", "尾部比值")]
    [InlineData("prior", "0,05", "触发前比值")] [InlineData("threshold", "NaN", "触发力")]
    public Task LiveImpactInputErrorsNameTheFieldAndRejectNumberGrouping(string field, string value, string label) => OnDispatcher(() =>
    {
        var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            vm.SignalCaptureMode = 1;
            switch (field)
            {
                case "target": vm.LiveImpactTarget = value; break;
                case "length": vm.LiveImpactLength = value; break;
                case "pre": vm.LiveImpactPreTrigger = value; break;
                case "threshold": vm.LiveImpactThreshold = value; break;
                case "tail": vm.LiveImpactTailLimit = value; break;
                case "prior": vm.LiveImpactPreLimit = value; break;
            }
            Assert.Contains(label, vm.LiveImpactSetupError); Assert.False(vm.CanStartSignalRecording);
        }
        finally { vm.DisposeSignals(); }
        return Task.CompletedTask;
    });

    [Fact]
    public Task LiveImpactEmptyTargetDoesNotShowBrokenCountOrInviteUnavailableStart() => OnDispatcher(() =>
    {
        var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            vm.SignalCaptureMode = 1; vm.LiveImpactTarget = "";
            Assert.Equal("合格 0 / — 次", vm.LiveImpactCount);
            Assert.Contains("先完成", vm.LiveImpactInstruction);
        }
        finally { vm.DisposeSignals(); }
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("")] [InlineData("4096,0")] [InlineData("4,096")] [InlineData("NaN")]
    [InlineData("Infinity")] [InlineData("999")] [InlineData("102401")] [InlineData("1e999")]
    public Task InvalidCaptureRateDisablesBothActionsAndNeverOpensDevice(string rate) => OnDispatcher(async () =>
    {
        using var files = new Files(); var provider = new IepeDiagnosticFixture(); var vm = new MainWindowViewModel(provider);
        try
        {
            await vm.RefreshVoltageDevicesAsync(); vm.ApplySignalSetup(IepeDiagnosticFixture.Setup(vm.SignalCaptureSetup));
            vm.VoltageRate = rate;
            Assert.False(vm.CanStartSignalRecording); Assert.False(vm.CanCheckIepe);
            var path = files.Path("invalid-rate.mtsignal");
            await vm.StartSignalRecordingAsync(path); await vm.CheckIepeAsync();
            Assert.Null(provider.LastStream); Assert.False(File.Exists(path)); Assert.False(vm.IsBusy);
        }
        finally { vm.DisposeSignals(); }
    });

    [Fact]
    public Task CommaRateCannotSilentlyOpenIepeDeviceAtTenTimesTheDisplayedRate() => OnDispatcher(async () =>
    {
        var provider = new IepeDiagnosticFixture(); var vm = new MainWindowViewModel(provider);
        try
        {
            await vm.RefreshVoltageDevicesAsync(); vm.ApplySignalSetup(IepeDiagnosticFixture.Setup(vm.SignalCaptureSetup));
            vm.VoltageRate = "4096,0"; await vm.CheckIepeAsync(); Assert.Null(provider.LastStream);
        }
        finally { vm.DisposeSignals(); }
    });

    [Fact]
    public Task IepeCheckDoesNotRequireCalibratedImpactRolesOrValidImpactTarget() => OnDispatcher(async () =>
    {
        var provider = new IepeDiagnosticFixture(); var vm = new MainWindowViewModel(provider);
        try
        {
            await vm.RefreshVoltageDevicesAsync(); vm.ApplySignalSetup(IepeDiagnosticFixture.Setup(vm.SignalCaptureSetup));
            vm.SignalCaptureMode = 1; vm.LiveImpactTarget = "";
            Assert.NotEmpty(vm.LiveImpactSetupError); Assert.False(vm.CanStartSignalRecording);
            Assert.True(vm.CanCheckIepe); await vm.CheckIepeAsync();
            Assert.NotNull(provider.LastStream); Assert.Equal(4096, provider.LastStream.Info.Settings.RequestedRateHz);
            Assert.Equal(1, provider.LastStream.DisposeCount); Assert.False(vm.HasError, vm.ErrorMessage);
            Assert.False(vm.HasSignalRecording); Assert.False(vm.CanStartSignalRecording);
        }
        finally { vm.DisposeSignals(); }
    });

    [Fact]
    public Task CaptureRateEditingRefreshesRealButtonsAndIgnoresEditsDuringDeviceOperation() => OnDispatcher(async () =>
    {
        var provider = new IepeDiagnosticFixture { DelayMilliseconds = 100 }; var vm = new MainWindowViewModel(provider);
        var view = new SignalCaptureView { DataContext = vm };
        try
        {
            await vm.RefreshVoltageDevicesAsync(); vm.ApplySignalSetup(IepeDiagnosticFixture.Setup(vm.SignalCaptureSetup)); Layout(view);
            var input = SortChildren(view).OfType<TextBox>().Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "连续采集请求采样率");
            var start = (Button)view.FindName("StartRecording"); var check = (Button)view.FindName("CheckIepe");
            input.Text = "4096,0"; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.False(start.IsEnabled); Assert.False(check.IsEnabled);
            input.Text = "4096.5"; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.True(start.IsEnabled); Assert.True(check.IsEnabled);
            var task = vm.CheckIepeAsync();
            try { Assert.True(vm.IsBusy); vm.VoltageRate = "8192"; Assert.Equal("4096.5", vm.VoltageRate); }
            finally { await task; }
            Assert.Equal(4096.5, provider.LastStream!.Info.Settings.RequestedRateHz);
        }
        finally { view.DataContext = null; vm.DisposeSignals(); }
    });

    [Theory] [InlineData("en-US")] [InlineData("de-DE")]
    public Task CaptureRateUsesSameInvariantNumberAsResolutionAndSavedHeader(string culture) => OnDispatcher(async () =>
    {
        using var files = new Files(); var previous = CultureInfo.CurrentCulture;
        var provider = new HardwareStub(); var vm = new MainWindowViewModel(provider);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            await vm.RefreshVoltageDevicesAsync(); vm.VoltageRate = "4.0965e3";
            Assert.True(vm.CanStartSignalRecording);
            Assert.Contains(vm.LiveImpactResolutions, r => r.Samples == 4096);
            await vm.StartSignalRecordingAsync(files.Path("fractional-rate.mtsignal"));
            Assert.False(vm.HasError, vm.ErrorMessage);
            using var reader = await ModalTesting.Storage.Signals.SignalFileReader.OpenAsync(vm.SignalFilePath);
            Assert.Equal(4096.5, reader.Header.RequestedRateHz); Assert.Equal(50000, reader.Header.ActualRateHz);
        }
        finally { CultureInfo.CurrentCulture = previous; vm.DisposeSignals(); }
    });

    [Fact]
    public Task CaptureRateRespectsSelectedDeviceAndCurrentChannelAggregateLimit() => OnDispatcher(async () =>
    {
        var vm = new MainWindowViewModel(new RateLimitedProvider());
        try
        {
            await vm.RefreshVoltageDevicesAsync(); vm.VoltageRate = "7000"; Assert.False(vm.CanStartSignalRecording);
            var setup = vm.SignalCaptureSetup;
            vm.ApplySignalSetup(new(setup.Id, setup.Revision + 1, [setup.Channels[0]])); Assert.True(vm.CanStartSignalRecording);
            vm.VoltageRate = "10001"; Assert.False(vm.CanStartSignalRecording);
            vm.VoltageRate = "1999"; Assert.False(vm.CanStartSignalRecording);
            vm.VoltageRate = "2000"; Assert.True(vm.CanStartSignalRecording);
        }
        finally { vm.DisposeSignals(); }
    });

    private sealed class RateLimitedProvider : IVoltageDeviceProvider
    {
        public IReadOnlyList<VoltageDevice> GetDevices() => [new("Limited", "OFFLINE", "TEST", false,
            ["Limited/ai0", "Limited/ai1"], new(true, 2, 2000, 10000, 12000, "Offline rate-limit fixture"))];
        public IVoltageStream Open(VoltageCaptureSettings settings) => throw new InvalidOperationException("Must not open during validation.");
    }
}
