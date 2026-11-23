using System.Globalization;
using System.IO;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private IepeDiagnosticSnapshot? iepeDiagnostics;
    private bool iepeChecking;
    private string iepeCheckNote = "";
    public IepeDiagnosticSnapshot? IepeDiagnostics => iepeDiagnostics;
    public bool IsIepeChecking => iepeChecking;
    public bool IepeStatusWarning => iepeDiagnostics?.RequiresStop == true || iepeCheckNote.Length > 0;
    public bool CanCheckIepe => CanStartSignalRecording && SignalCaptureSetup.Channels.Any(c => c.Input?.ExcitationAmps > 0);
    public RelayCommand CheckIepeCommand { get; private set; } = null!;
    public RelayCommand CancelIepeCheckCommand { get; private set; } = null!;
    public string IepeStatusText => iepeChecking ? "IEPE 线路：正在供电、等待稳定并检测…"
        : iepeDiagnostics?.RequiresStop == true ? "IEPE 线路：" + string.Join("；", iepeDiagnostics.Channels.Where(c => c.RequiresStop).Select(c => $"{c.PhysicalChannel} {c.Description}"))
        : iepeCheckNote.Length > 0 ? "IEPE 线路：" + iepeCheckNote
        : iepeDiagnostics is null ? "IEPE 线路：尚未检测"
        : iepeDiagnostics.CheckedUtc is null ? iepeDiagnostics.Channels.All(c => c.State == IepeLineState.Disabled)
            ? "IEPE 线路：未启用供电，不检测" : "IEPE 线路：尚未得到线路检测结果"
        : IsSignalRecording ? "IEPE 线路：本次检查未检出开路/短路" : "IEPE 线路：上次检查未检出开路/短路";
    public string IepeStatusDetail
    {
        get
        {
            if (iepeDiagnostics is null) return "按“通道与传感器”设置检测；采集时自动检查。“检查 IEPE 线路”约需 5—6 秒，会供电，结束时主动关闭 IEPE，不保存波形。";
            var lines = iepeDiagnostics.Channels.Select(c =>
            {
                var channel = SignalCaptureSetup.Channels.FirstOrDefault(i => string.Equals(i.InputChannel, c.PhysicalChannel, StringComparison.OrdinalIgnoreCase));
                var label = channel is null ? c.PhysicalChannel : $"{channel.Name}{(channel.Sensor is null ? "" : " / " + channel.Sensor.Name)} · {c.PhysicalChannel}";
                return $"{label}：{c.Description}" + (c.Detail.Length > 0 ? "\n" + c.Detail : "");
            });
            var observed = iepeDiagnostics.CheckedUtc is { } time ? $"\n检测时间：{time.ToLocalTime():HH:mm:ss}；检测结束后的接线变化不反映在此结果中。" : "";
            return string.Join("\n", lines) + observed + "\n仅检查开路/短路；未检出故障不代表传感器灵敏度、安装或振动测量正常。";
        }
    }
    private void NotifyIepeDiagnostics()
    {
        Changed(nameof(IepeDiagnostics)); Changed(nameof(IepeStatusText)); Changed(nameof(IepeStatusDetail)); Changed(nameof(IepeStatusWarning));
        Changed(nameof(IsIepeChecking)); Changed(nameof(CanCheckIepe));
        CheckIepeCommand?.Refresh(); CancelIepeCheckCommand?.Refresh();
    }
    private void ResetIepeDiagnostics()
    { iepeDiagnostics = null; iepeCheckNote = ""; NotifyIepeDiagnostics(); }
    private void ApplyIepeDiagnostics(IepeDiagnosticSnapshot? value)
    { iepeDiagnostics = value; NotifyIepeDiagnostics(); }

    public async Task CheckIepeAsync()
    {
        if (!CanCheckIepe) return;
        VoltageCaptureSettings settings;
        try
        {
            var inputs = ResolveSignalInputs(); var setup = SignalCaptureSetup;
            if (inputs.Any(string.IsNullOrWhiteSpace) || inputs.Distinct(StringComparer.OrdinalIgnoreCase).Count() != inputs.Length)
                throw new ArgumentException("请在“通道与传感器”中为每个通道选择不同的物理输入。");
            settings = new(SelectedVoltageDevice!.Name, inputs.Select((p, i) => new VoltageInput(p,
                setup.Channels[i].Input?.Coupling ?? InputCoupling.DC, SelectedVoltageDevice.Capabilities.InputRangeVolts,
                setup.Channels[i].Input?.ExcitationAmps ?? 0)).ToArray(), double.Parse(VoltageRate, CultureInfo.InvariantCulture), 4096);
            SelectedVoltageDevice.Capabilities.Validate(settings);
        }
        catch (Exception e) when (IsSignalError(e)) { ErrorMessage = e.Message; return; }
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        voltageCancellation = stop; iepeChecking = true; iepeCheckNote = ""; IsBusy = true; ErrorMessage = "";
        ApplyIepeDiagnostics(IepeDiagnosticSnapshot.Pending(settings.Inputs));
        StatusText = "正在检查 IEPE 线路；请勿敲击、触摸传感器或插拔接头。检查结束会主动关闭 IEPE。";
        IepeDiagnosticSnapshot? observed = null;
        try
        {
            await Task.Run(async () =>
            {
                stop.Token.ThrowIfCancellationRequested();
                using var stream = voltageProvider.Open(settings);
                try
                {
                    await foreach (var block in stream.ReadAsync(stop.Token).ConfigureAwait(false)) { break; }
                }
                finally { observed = stream.IepeDiagnostics; }
            });
            if (observed?.CheckedUtc is null)
                throw new IOException("当前数据源未提供有效的 IEPE 故障检测结果。");
            if (observed.RequiresStop) throw new IOException(observed.ProblemDescription);
            StatusText = "IEPE 线路检查结束，未检出开路/短路；不代表传感器标定或安装已通过验证。";
        }
        catch (OperationCanceledException)
        { iepeCheckNote = "检查已取消或超时，未完成诊断"; StatusText = iepeCheckNote; }
        catch (Exception e) when (IsVoltageError(e))
        {
            iepeCheckNote = observed?.RequiresStop == true ? "检查发现异常，已结束" : "检查未成功完成，请查看错误说明";
            ErrorMessage = e is IOException && observed?.RequiresStop == true && e.Message.StartsWith("IEPE 线路检测", StringComparison.Ordinal)
                ? string.Join("；", observed.Channels.Where(c => c.RequiresStop).Select(c => $"{c.PhysicalChannel}：{c.Description}")) + "。展开 IEPE 线路查看详情。"
                : VoltageError(e);
            StatusText = "IEPE 线路检查：" + ErrorMessage;
        }
        finally
        {
            iepeDiagnostics = observed ?? iepeDiagnostics; iepeChecking = false; voltageCancellation = null; IsBusy = false;
            NotifyIepeDiagnostics();
        }
    }
}
