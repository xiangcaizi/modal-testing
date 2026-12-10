using System.Globalization;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    public string SignalCaptureRateError => TryCaptureRate(out _, out var error) ? "" : error;
    public string SignalStartBlockReason => IsBusy ? "当前操作尚未结束，请稍候。"
        : SelectedVoltageDevice is null ? "请先刷新并选择采集设备。"
        : !SelectedVoltageDevice.Capabilities.Supported ? SelectedVoltageDevice.Capabilities.Description
        : SignalCaptureSetupError.Length > 0 ? SignalCaptureSetupError
        : SignalCaptureRateError.Length > 0 ? SignalCaptureRateError : LiveImpactSetupError;
    private bool CanUseSignalHardware => !IsBusy && SelectedVoltageDevice?.Capabilities.Supported == true &&
        SignalCaptureRateError.Length == 0 && SignalCaptureSetupError.Length == 0;
    public string SignalCaptureSetupError
    {
        get
        {
            if (SelectedVoltageDevice is not { Capabilities.Supported: true } device) return "";
            try { _ = ReadSignalCaptureInputs(device); return ""; }
            catch (Exception error) when (IsSignalError(error)) { return error.Message; }
        }
    }

    private InputCoupling ResolveSignalCoupling(SignalChannelSetup channel) => channel.Input?.Coupling
        ?? SelectedVoltageDevice?.Capabilities.Couplings.FirstOrDefault() ?? InputCoupling.DC;

    private VoltageInput[] ReadSignalCaptureInputs(VoltageDevice device)
    {
        var channels = SignalCaptureSetup.Channels;
        var capabilities = device.Capabilities;
        if (channels.Count > capabilities.MaximumChannels)
            throw new ArgumentException($"当前配置有 {channels.Count} 个通道，设备最多支持 {capabilities.MaximumChannels} 个；请在“通道与传感器”中移除多余通道。");
        var physical = ResolveSignalInputs(); var result = new VoltageInput[channels.Count];
        for (var i = 0; i < channels.Count; i++)
        {
            var channel = channels[i]; var coupling = ResolveSignalCoupling(channel); var current = channel.Input?.ExcitationAmps ?? 0;
            if (string.IsNullOrWhiteSpace(physical[i]))
                throw new ArgumentException($"{channel.Name}：请在“通道与传感器”中重新绑定当前设备的物理输入。");
            if (!capabilities.Couplings.Contains(coupling))
                throw new ArgumentException($"{channel.Name}：当前设备不支持 {coupling} 耦合，请在“通道与传感器”中重新选择。");
            if (current > 0 && !capabilities.IepeCurrents.Contains(current))
                throw new ArgumentException($"{channel.Name}：当前设备不支持 IEPE {current * 1000:G4} mA，请在“通道与传感器”中重新选择供电。");
            result[i] = new(physical[i], coupling, capabilities.InputRangeVolts, current);
        }
        if (physical.Distinct(StringComparer.OrdinalIgnoreCase).Count() != physical.Length)
            throw new ArgumentException("请在“通道与传感器”中为每个通道选择不同的物理输入。");
        return result;
    }

    private bool TryCaptureRate(out double rate, out string error)
    {
        error = "请输入 1000—102400 Hz 内的有效采样率；小数用英文句点，不使用逗号。";
        if (!double.TryParse(VoltageRate, NumberStyles.Float, CultureInfo.InvariantCulture, out rate) || !VoltageCaptureSettings.ValidRate(rate)) return false;
        if (SelectedVoltageDevice is { Capabilities.Supported: true } device)
        {
            var capabilities = device.Capabilities;
            var minimum = Math.Max(1000, capabilities.MinimumRateHz);
            var maximum = Math.Min(102400, capabilities.MaximumRateHz);
            if (capabilities.AggregateRateHz is { } aggregate) maximum = Math.Min(maximum, aggregate / SignalCaptureSetup.Channels.Count);
            if (!double.IsFinite(minimum) || !double.IsFinite(maximum) || minimum > maximum)
            { error = "当前设备与通道配置没有可用的采样率范围。"; return false; }
            if (rate < minimum || rate > maximum)
            {
                error = string.Create(CultureInfo.InvariantCulture, $"当前设备、{SignalCaptureSetup.Channels.Count} 个通道的采样率须在 {minimum:G9}—{maximum:G9} Hz 内。");
                return false;
            }
        }
        error = ""; return true;
    }

    // Recording and the standalone line check must configure identical inputs and conditioning.
    private VoltageCaptureSettings ReadSignalCaptureSettings()
    {
        if (!TryCaptureRate(out var rate, out var error)) throw new ArgumentException(error);
        var device = SelectedVoltageDevice ?? throw new ArgumentException("请选择采集设备。");
        var settings = new VoltageCaptureSettings(device.Name, ReadSignalCaptureInputs(device), rate, 4096);
        device.Capabilities.Validate(settings);
        return settings;
    }

    private void RefreshCaptureInputs()
    {
        Changed(nameof(SignalCaptureRateError)); Changed(nameof(LiveImpactTiming)); Changed(nameof(LiveImpactInstruction));
        Changed(nameof(SignalCaptureSetupError)); Changed(nameof(SignalSetupSummary)); Changed(nameof(IepeStatusDetail));
        NotifyLiveImpactRate();
        RefreshVoltageCommands();
    }
}
