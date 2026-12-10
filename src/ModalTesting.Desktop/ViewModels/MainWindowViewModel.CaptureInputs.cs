using System.Globalization;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    public string SignalCaptureRateError => TryCaptureRate(out _, out var error) ? "" : error;
    private bool CanUseSignalHardware => !IsBusy && SelectedVoltageDevice?.Capabilities.Supported == true && SignalCaptureRateError.Length == 0;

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
        var inputs = ResolveSignalInputs(); var setup = SignalCaptureSetup;
        if (inputs.Any(string.IsNullOrWhiteSpace) || inputs.Distinct(StringComparer.OrdinalIgnoreCase).Count() != inputs.Length)
            throw new ArgumentException("请在“通道与传感器”中为每个通道选择不同的物理输入；设备改变后需重新绑定。");
        var settings = new VoltageCaptureSettings(device.Name, inputs.Select((p, i) => new VoltageInput(p,
            setup.Channels[i].Input?.Coupling ?? device.Capabilities.Couplings.First(), device.Capabilities.InputRangeVolts,
            setup.Channels[i].Input?.ExcitationAmps ?? 0)).ToArray(), rate, 4096);
        device.Capabilities.Validate(settings);
        return settings;
    }

    private void RefreshCaptureInputs()
    {
        Changed(nameof(SignalCaptureRateError)); Changed(nameof(LiveImpactTiming)); Changed(nameof(LiveImpactInstruction));
        Changed(nameof(LiveImpactResolutions)); Changed(nameof(LiveImpactResolutionSamples));
        RefreshVoltageCommands();
    }
}
