using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task IepeCheckUsesCurrentInputsWithoutCreatingRecordingAndSettingsChangesInvalidateIt() => OnDispatcher(async () =>
    {
        var provider = new IepeDiagnosticFixture(); var model = new MainWindowViewModel(provider);
        var view = new SignalCaptureView { DataContext = model };
        try
        {
            await model.RefreshVoltageDevicesAsync(); Assert.False(model.CanCheckIepe);
            Assert.True(model.ApplySignalSetup(IepeDiagnosticFixture.Setup(model.SignalCaptureSetup)));
            Assert.True(model.CanCheckIepe); await model.CheckIepeAsync();
            Layout(view); await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.False(model.HasError, model.ErrorMessage); Assert.False(model.HasSignalRecording);
            Assert.Contains("上次检查未检出", ((TextBlock)view.FindName("IepeSummary")).Text);
            Assert.Contains("加速度计 · DevFixture/ai2", model.IepeStatusDetail);
            Assert.Contains("不代表", model.IepeStatusDetail); Assert.False(model.IsIepeChecking); Assert.False(model.IsBusy);
            Assert.Equal(new[] { "DevFixture/ai2", "DevFixture/ai0" }, provider.LastStream!.Info.Settings.Inputs.Select(i => i.PhysicalChannel));
            Assert.Equal(1, provider.LastStream.DisposeCount);
            model.ApplySignalSetup(IepeDiagnosticFixture.Setup(model.SignalCaptureSetup));
            Assert.Null(model.IepeDiagnostics); Assert.Contains("尚未检测", model.IepeStatusText);
        }
        finally { view.DataContext = null; model.DisposeSignals(); }
    });
    [Theory]
    [InlineData(IepeLineState.OpenCircuit,0)] [InlineData(IepeLineState.ShortCircuit,2)] [InlineData(IepeLineState.Unavailable,2)]
    public Task IepeRecordingFaultRemainsOnCaptureAndReopensInterruptedPrefix(IepeLineState state, int priorBlocks) => OnDispatcher(async () =>
    {
        using var files = new Files(); var provider = new IepeDiagnosticFixture { State=state, FaultAfterBlocks=priorBlocks };
        var model = new MainWindowViewModel(provider); var view = new SignalCaptureView { DataContext=model };
        try
        {
            await model.RefreshVoltageDevicesAsync(); model.ApplySignalSetup(IepeDiagnosticFixture.Setup(model.SignalCaptureSetup));
            var path = files.Path("iepe-fault.mtsignal"); await model.StartSignalRecordingAsync(path);
            Layout(view); await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.True(model.HasError); Assert.True(model.IepeStatusWarning); Assert.Equal(9,model.SelectedTab);
            Assert.Contains("DevFixture/ai2", ((TextBlock)view.FindName("IepeSummary")).Text);
            Assert.Equal(state,model.IepeDiagnostics!.Channels[0].State); Assert.False(model.IsBusy);
            using var reader = await SignalFileReader.OpenAsync(path);
            Assert.Equal(priorBlocks*256,reader.SampleCount); Assert.Equal(SignalCompletion.Interrupted,reader.Footer.Completion);
            Assert.Contains("IEPE 线路检测",reader.Footer.Message); Assert.Contains("DevFixture/ai2",reader.Footer.Message);
            Assert.Equal(1,provider.LastStream!.DisposeCount);
        }
        finally { view.DataContext=null; model.DisposeSignals(); }
    });
    [Fact]
    public Task CancellingIepeCheckNeverReusesAnEarlierCleanStatus() => OnDispatcher(async () =>
    {
        var provider = new IepeDiagnosticFixture(); var model = new MainWindowViewModel(provider);
        try
        {
            await model.RefreshVoltageDevicesAsync(); model.ApplySignalSetup(IepeDiagnosticFixture.Setup(model.SignalCaptureSetup));
            await model.CheckIepeAsync(); Assert.Contains("未检出", model.IepeStatusText);
            provider.DelayMilliseconds=5000;
            var check=model.CheckIepeAsync(); Assert.True(model.IsIepeChecking); Assert.False(model.CanCheckIepe);
            Assert.True(model.CancelIepeCheckCommand.CanExecute(null)); model.CancelIepeCheckCommand.Execute(null); await check;
            Assert.Contains("未完成诊断", model.IepeStatusText); Assert.DoesNotContain("未检出",model.IepeStatusText);
            Assert.False(model.IsBusy); Assert.False(model.IsIepeChecking); Assert.False(model.HasSignalRecording);
        }
        finally { model.DisposeSignals(); }
    });
    [Theory] [InlineData(false)] [InlineData(true)]
    public Task MissingDiagnosticOrCleanupFailureDoesNotClaimSuccessfulCheck(bool failCleanup) => OnDispatcher(async () =>
    {
        var provider=new IepeDiagnosticFixture { MissingDiagnostic=!failCleanup, FailCleanup=failCleanup };
        var model=new MainWindowViewModel(provider);
        try
        {
            await model.RefreshVoltageDevicesAsync(); model.ApplySignalSetup(IepeDiagnosticFixture.Setup(model.SignalCaptureSetup));
            await model.CheckIepeAsync(); Assert.True(model.HasError); Assert.True(model.IepeStatusWarning);
            Assert.Contains("未成功完成",model.IepeStatusText); Assert.False(model.IsBusy);
            if (failCleanup) Assert.Contains("未能确认 IEPE 已关闭",model.ErrorMessage);
        }
        finally { model.DisposeSignals(); }
    });
}
