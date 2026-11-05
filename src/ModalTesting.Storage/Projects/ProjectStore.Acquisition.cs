using ModalTesting.Core.Acquisition;

namespace ModalTesting.Storage.Projects;

public sealed partial class ProjectStore
{
    private static ChannelDocument ToDocument(ChannelSettings c) => new(c.Name, c.Point, c.Direction, c.Quantity, c.VoltsPerUnit, c.RangeVolts);
    private static ChannelSettings FromDocument(ChannelDocument c) => new(c.Name, c.Point, c.Direction, c.Quantity, c.VoltsPerUnit, c.RangeVolts);
    private static SettingsDocument ToDocument(AcquisitionSettings s) => new(s.SampleRateHz, s.SampleCount, s.PreTriggerSamples,
        s.TriggerNewtons, ToDocument(s.Force), ToDocument(s.Response));
    private static AcquisitionSettings FromDocument(SettingsDocument s) => new(s.SampleRateHz, s.SampleCount, s.PreTriggerSamples,
        s.TriggerNewtons, FromDocument(s.Force), FromDocument(s.Response));
    private static AcquisitionDocument? ToDocument(AcquisitionSession? session) => session is null ? null : new(ToDocument(session.Settings),
        session.Entries.Select(e => new ImpactDocument(e.Record.Id, e.Record.CapturedUtc, e.Record.Origin, e.Record.Source,
            ToDocument(e.Record.Settings), e.Record.StartSample,
            e.Record.Samples.Select(s => new VoltageDocument(s.ForceVolts, s.ResponseVolts)).ToArray(), e.Decision, e.Reason)).ToArray());
    private static AcquisitionSession? FromDocument(AcquisitionDocument? document) => document is null ? null :
        new(FromDocument(document.Settings), document.Records.Select(r => new ImpactEntry(new ImpactRecord(r.Id, r.CapturedUtc,
            r.Origin, r.Source, FromDocument(r.Settings), r.StartSample,
            r.Samples.Select(s => new VoltageSample(s.ForceVolts, s.ResponseVolts))), r.Decision, r.Reason)));

    private static void ValidateAcquisition(AcquisitionDocument? document)
    {
        if (document is null) return;
        CheckSettings(document.Settings);
        if (document.Records is null || document.Records.Length > AcquisitionSession.MaximumRecords ||
            document.Records.Any(r => r is null || r.Samples is null) ||
            document.Records.Sum(r => (long)r.Samples.Length) > AcquisitionSession.MaximumTotalSamples)
            throw new FormatException("敲击记录为空或超过数量/总点数上限。");
        foreach (var record in document.Records)
        {
            CheckSettings(record.Settings); CheckText(record.Source, "敲击来源");
            if (record.Samples.Length != record.Settings.SampleCount || record.Samples.Any(s => s is null))
                throw new FormatException("敲击数据点数与设置不一致或包含空项。");
        }
    }
    private static void CheckSettings(SettingsDocument? settings)
    {
        if (settings is null || settings.Force is null || settings.Response is null) throw new FormatException("缺少双通道采集设置。");
        // Validate calibration before allocating any derived records.
        _ = FromDocument(settings);
    }
}
