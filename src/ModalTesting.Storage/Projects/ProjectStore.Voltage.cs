using ModalTesting.Core.Acquisition;

namespace ModalTesting.Storage.Projects;

public sealed partial class ProjectStore
{
    private static VoltageInputDocument ToDocument(VoltageInput input) =>
        new(input.PhysicalChannel, input.Coupling, input.RangeVolts, input.ExcitationAmps);
    private static VoltageInput FromDocument(VoltageInputDocument input) =>
        new(input.PhysicalChannel, input.Coupling, input.RangeVolts, input.ExcitationAmps);
    private static RawVoltageDocument? ToDocument(VoltageRecord? record)
    {
        if (record is null) return null;
        var device = record.Info.Device; var settings = record.Info.Settings;
        return new(record.Id, record.CompletedUtc,
            new(device.Name, device.Product, device.SerialNumber, device.IsSimulated, device.InputChannels.ToArray()),
            new(settings.DeviceName, ToDocument(settings.Channel1), ToDocument(settings.Channel2), settings.RequestedRateHz, settings.SampleCount),
            record.Info.ActualRateHz, record.Samples.Select(s => new RawVoltageSampleDocument(s.Channel1Volts, s.Channel2Volts)).ToArray());
    }
    private static VoltageRecord? FromDocument(RawVoltageDocument? document)
    {
        if (document is null) return null;
        var d = document.Device; var s = document.Settings;
        var device = new VoltageDevice(d.Name, d.Product, d.SerialNumber, d.IsSimulated, d.InputChannels);
        var settings = new VoltageCaptureSettings(s.DeviceName, FromDocument(s.Channel1), FromDocument(s.Channel2), s.RequestedRateHz, s.SampleCount);
        return new(document.Id, document.CompletedUtc, new VoltageStreamInfo(device, settings, document.ActualRateHz),
            document.Samples.Select(p => new RawVoltageSample(p.Channel1Volts, p.Channel2Volts)));
    }
    private static void ValidateVoltage(RawVoltageDocument? document)
    {
        if (document is null) return;
        if (document.Device is null || document.Device.InputChannels is null || document.Settings is null ||
            document.Settings.Channel1 is null || document.Settings.Channel2 is null || document.Samples is null ||
            document.Samples.Length is < 256 or > VoltageCaptureSettings.MaximumSamples ||
            document.Samples.Length != document.Settings.SampleCount || document.Samples.Any(s => s is null))
            throw new FormatException("硬件电压记录的设备、配置或完整样本缺失或超限。");
        _ = FromDocument(document);
    }
}
