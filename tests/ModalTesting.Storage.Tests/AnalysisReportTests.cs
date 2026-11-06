using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Storage.Exports;
using ModalTesting.TestSupport;

namespace ModalTesting.Storage.Tests;

public sealed class AnalysisReportTests
{
    private static AnalysisReport Prepare(ModalProject project, ExportSource source) => AnalysisReport.Prepare(project, source, "测试工程", "有未保存的更改", "0.17.0");
    [Fact]
    public void SharedScopeHasExactParametersShapesAndSignedInputs()
    {
        var items = SharedModalFixture.Create(); var result = SharedModalFixture.Exact(items);
        var report = Prepare(new(items, items[4].Definition.Id, sharedModal: result), ExportSource.SharedModes);
        Assert.Equal(result.Input.Fingerprint, report.InputFingerprint); Assert.Equal(5, report.Measurements.Count);
        Assert.Equal(10, report.Charts.Count); Assert.Equal(2, report.Tables[0].Rows.Count);
        Assert.Equal("120", report.Tables[0].Rows[0][1]); Assert.Equal("2.5", report.Tables[0].Rows[1][2]);
        var shape = report.Tables.Single(t => t.Title == "相对振型与逐点误差");
        Assert.Equal("0.2", shape.Rows.Single(r => r[0] == "P3" && r[1] == "2")[2]);
        Assert.All(report.Charts, c => Assert.All(c.Traces, t => Assert.Equal(c.Frequencies.Count, t.Values.Count)));
        Assert.Contains(report.Fields, f => f.Value.Contains("原始采集方式未记录"));
    }
    [Fact]
    public void SelectingRawMeasurementDoesNotIncludeOtherPointsOrSharedModes()
    {
        var items = SharedModalFixture.Create(); var report = Prepare(new(items, items[3].Definition.Id, sharedModal: SharedModalFixture.Exact(items)), ExportSource.ImportedFrf);
        Assert.Single(report.Measurements); Assert.Equal(items[3].Definition.Id, report.Measurements[0].Definition.Id);
        Assert.Single(report.Charts); Assert.Empty(report.Tables);
        Assert.Equal(items[3].Data.Frf!.Samples.Count, report.Charts[0].Frequencies.Count);
        Assert.Equal(items[3].Data.Frf!.Samples[0].Magnitude, report.Charts[0].Traces[0].Values[0]);
    }
    [Fact]
    public void SingleAverageHasNoFakeCoherenceAndKeepsSimulationAndRecordIdentity()
    {
        var items = SharedModalFixture.Create(spectral: true); var report = Prepare(new(items, items[0].Definition.Id), ExportSource.ImpactH1);
        Assert.Single(report.Charts); Assert.Equal("m/s²/N", report.Charts[0].Unit);
        Assert.Contains(report.Warnings, w => w.Contains("只有 1 条")); Assert.Contains(report.Warnings, w => w.Contains("模拟"));
        Assert.Contains(report.Fields, f => f.Value.Contains("相干不可用"));
        Assert.Contains(report.Fields, f => f.Name.Contains(items[0].Data.Acquisition!.Entries[0].Record.Id.ToString("D")));
    }
    [Fact]
    public void SharedH1KeepsConversionAndCalibrationProvenance()
    {
        var items = SharedModalFixture.Create(spectral: true); var report = Prepare(new(items, items[1].Definition.Id, sharedModal: SharedModalFixture.Exact(items, true)), ExportSource.SharedModes);
        Assert.Equal(10, report.Charts.Count); Assert.All(report.Charts, c => Assert.Equal("m/N", c.Unit));
        Assert.Equal(5, report.Fields.Count(f => f.Value.Contains(SpectralFitInput.Conversion)));
        Assert.Contains(report.Fields, f => f.Value.Contains("0.01 V/N"));
        Assert.Contains(report.Fields, f => f.Value.Contains("不代表已完成实物标定"));
    }
    [Fact]
    public void HighResidualWarningsAreRetained()
    {
        var items = SharedModalFixture.Create(wrongPhase: true); var result = SharedModalFixture.Exact(items);
        var report = Prepare(new(items, items[0].Definition.Id, sharedModal: result), ExportSource.SharedModes);
        Assert.Contains(report.Warnings, w => w.Contains("重构误差偏大"));
        Assert.All(result.Warnings, w => Assert.Contains(w, report.Warnings));
        Assert.Contains(report.Fields, f => f.Name == "相对重构误差 (%)" && double.Parse(f.Value, System.Globalization.CultureInfo.InvariantCulture) > 5);
    }
    [Fact]
    public void MissingOrInvalidatedResultIsRejected()
    {
        var items = SharedModalFixture.Create(); var project = new ModalProject(items, items[0].Definition.Id);
        Assert.Throws<ArgumentException>(() => Prepare(project, ExportSource.SharedModes));
        Assert.Throws<ArgumentException>(() => Prepare(project, ExportSource.ImportedFit));
        Assert.Throws<ArgumentException>(() => Prepare(project, (ExportSource)999));
    }
    [Fact]
    public void H1GapsAreNullAndMultipleRecordsHaveTheirOwnSensitivity()
    {
        var project = AnalyticSpectrum.AssessedProject(true); var report = Prepare(project, ExportSource.ImpactH1);
        var curve = report.Charts.Single(c => c.Title.Contains("敲击 H1"));
        Assert.Equal(project.Spectra!.Bins.Count(b => b.H1 is null), curve.Traces[0].Values.Count(v => v is null));
        Assert.Equal(project.Spectra.AverageCount, report.Fields.Count(f => f.Name.Contains(" / 记录 ")));
    }
    [Fact]
    public void JointResultPreservesFingerprintParametersAndOriginalScope()
    {
        var project = AnalyticSpectrum.AssessedProject(true); var report = Prepare(project, ExportSource.JointFit);
        Assert.Equal(project.MultiMode!.SourceFingerprint, report.InputFingerprint);
        Assert.Contains(report.Fields, f => f.Name == "扰动检查");
        Assert.Contains(report.Tables, t => t.Title == "固定阶数扰动检查");
        Assert.Contains(report.Fields, f => f.Value == SpectralFitInput.Conversion || f.Value.Contains(SpectralFitInput.Conversion));
    }
    [Fact]
    public void AvailableCoherenceAndPerRecordCalibrationArePreserved()
    {
        var original = AnalyticSpectrum.CreateProject(); var r = original.Acquisition!.Entries[0].Record; var s = r.Settings;
        var settings = new AcquisitionSettings(s.SampleRateHz, s.SampleCount, s.PreTriggerSamples, s.TriggerNewtons,
            new("force", s.Force.Point, s.Force.Direction, SignalQuantity.Force, .02, 10), s.Response);
        var second = new ImpactRecord(Guid.NewGuid(), r.CapturedUtc.AddSeconds(3), CaptureOrigin.Replay, "second-record", settings, 0, r.Samples);
        var session = new AcquisitionSession(s, [new(r, ImpactDecision.Accepted, ""), new(second, ImpactDecision.Accepted, "")]);
        var spectrum = new SpectralAnalysis(session, original.SpectralOptions, original.Spectra!.Bins.Select(b => b.Density));
        var project = new ModalProject(null, null, null, null, null, session, spectra: spectrum);
        var report = Prepare(project, ExportSource.ImpactH1);
        var coherence = report.Charts.Single(c => c.Title.EndsWith("相干"));
        Assert.Equal(spectrum.Bins.Select(b => b.Coherence), coherence.Traces[0].Values);
        Assert.Contains(report.Fields, f => f.Value.Contains("0.01 V/N")); Assert.Contains(report.Fields, f => f.Value.Contains("0.02 V/N"));
        Assert.Contains(report.Fields, f => f.Value.Contains("包含回放记录")); Assert.Contains(report.Warnings, w => w.Contains("模拟"));
    }
}
