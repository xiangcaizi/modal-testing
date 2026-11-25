using ModalTesting.Core.Models;

namespace ModalTesting.Storage.Projects;

public sealed partial class ProjectStore
{
    private static ProjectDocument ToDocument(ModalProject project)
    {
        var global = ToLegacyDocument(new ModalProject(null, project.Cmp, null, null, project.SelectedModeNumber, voltageRecord: project.VoltageRecord));
        var measurements = project.Measurements.Select(m =>
        {
            var d = ToLegacyDocument(new ModalProject([m], m.Definition.Id));
            return new MeasurementDocument(m.Definition.Id, m.Definition.Name, m.Definition.Response, m.Definition.Excitation,
                d.Frf, d.Fit, d.View, d.Acquisition, d.Spectral, d.SpectralFit, d.MultiMode, ToDocument(m.Data.SignalTransfer), ToDocument(m.Data.AdvancedModal));
        }).ToArray();
        return global with { Version = FormatVersion, Frf = null, Fit = null, View = null, Acquisition = null,
            Spectral = null, SpectralFit = null, MultiMode = null, Measurements = measurements, SelectedMeasurementId = project.SelectedMeasurementId, SharedModal = ToDocument(project.SharedModal),
            Structure = project.Structure.Edges.Count == 0 ? null : new(StructureGeometry.Format, project.Structure.Edges.ToArray()), SignalSetup = project.SignalSetup,
            Signals = project.Signals is null ? null : new(project.Signals.ActiveId, project.Signals.Records.ToArray()),
            SignalSensors = project.SignalSensors.Components.Count == 0 ? null : project.SignalSensors, Workbench = ToDocument(project.Workbench), AdvancedSharedModal = ToDocument(project.AdvancedSharedModal), Cmif = ToDocument(project.Cmif), Polyreference = ToDocument(project.Polyreference), AnalysisVersions = project.AnalysisVersions.Select(ToDocument).ToArray() };
    }

    // Reuse the established data validation and reconstruction, with no nested projects on disk.
    private static ProjectDocument MeasurementDataDocument(ProjectDocument parent, MeasurementDocument m) =>
        new(Format, 7, parent.ApplicationVersion, parent.SavedUtc, m.Frf, null, m.Fit, m.View, null,
            m.Acquisition, m.Spectral, null, m.SpectralFit, m.MultiMode);

    private static void ValidateMeasurements(ProjectDocument document)
    {
        if (document.Version < 8)
        {
            if (document.Measurements is not null || document.SelectedMeasurementId is not null)
                throw new FormatException("版本 1—7 工程不能包含测量集合。");
            return;
        }
        if (document.Measurements is not { Length: >= 1 and <= ModalProject.MaximumMeasurements } items ||
            items.Any(m => m is null) || document.SelectedMeasurementId is null)
            throw new FormatException("测量集合或选中测量项无效。");
        if (document.Frf is not null || document.Fit is not null || document.View is not null || document.Acquisition is not null ||
            document.Spectral is not null || document.SpectralFit is not null || document.MultiMode is not null)
            throw new FormatException("版本 8 及以后的测量数据必须保存在测量集合内。");
        if (items.Select(m => m.Id).Distinct().Count() != items.Length ||
            items.Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Length ||
            !items.Any(m => m.Id == document.SelectedMeasurementId))
            throw new FormatException("测量项 ID、名称重复或选中测量项不存在。");
        foreach (var m in items)
        {
            if (document.Version < 31 && m.AdvancedModal?.RefinementAdopted == true) throw new FormatException("旧工程版本不能包含单响应精修采用状态。");
            if (document.Version < 15 && m.SignalTransfer is not null) throw new FormatException("旧工程版本不能包含连续 H1 来源。");
            if (document.Version < 16 && m.SignalTransfer?.Source?.Impacts is not null) throw new FormatException("旧工程版本不能包含敲击分段复核。");
            if (document.Version < 28 && m.AdvancedModal?.Refinement is not null) throw new FormatException("旧工程版本不能包含单响应精修结果。");
            if (document.Version < 29 && m.AdvancedModal?.CandidateReview is not null) throw new FormatException("旧工程版本不能包含单响应候选复核。");
            if (document.Version < 20 && m.AdvancedModal is not null) throw new FormatException("旧工程版本不能包含高级识别结果。");
            _ = new MeasurementDefinition(m.Id, m.Name, m.Response, m.Excitation);
            ValidateDocument(MeasurementDataDocument(document, m));
            if (m.SignalTransfer is not null || m.AdvancedModal is not null) _ = RestoreTransferData(document, m);
        }
    }

    private static ModalProject FromMeasurements(ProjectDocument document)
    {
        var global = FromDocument(document with { Version = 7, Measurements = null, SelectedMeasurementId = null, SharedModal = null, Structure = null, SignalSetup = null, Signals = null, SignalSensors = null, Workbench = null, AdvancedSharedModal = null, Cmif = null, Polyreference = null, AnalysisVersions = null });
        var items = document.Measurements!.Select(m => new Measurement(
            new MeasurementDefinition(m.Id, m.Name, m.Response, m.Excitation),
            RestoreTransferData(document, m))).ToArray();
        return new ModalProject(items, document.SelectedMeasurementId!.Value, global.Cmp, global.SelectedModeNumber, global.VoltageRecord, FromDocument(document.SharedModal, items), document.Structure is null ? null : new StructureGeometry(document.Structure.Edges), document.SignalSetup,
            document.Signals is null ? null : new(document.Signals.ActiveId, document.Signals.Records), document.SignalSensors, FromDocument(document.Workbench), FromDocument(document.AdvancedSharedModal, items), FromDocument(document.Cmif, items), FromDocument(document.Polyreference, items), RestoreVersions(document));
    }

    private static SignalTransferDocument? ToDocument(ModalTesting.Core.Signals.SignalTransferInput? input) => input is null ? null : new(
        input.Spectrum.AlgorithmId, ModalTesting.Core.Signals.SignalTransferInput.Conversion,
        input.Spectrum.Fingerprint, input.Spectrum.Source,
        input.Spectrum.Bins.Select(b => new SpectralDensityDocument(b.Density.Force, b.Density.Response, b.Density.Cross.Real, b.Density.Cross.Imaginary)).ToArray(), input.MinimumHz, input.MaximumHz);

    private static MeasurementData RestoreTransferData(ProjectDocument parent, MeasurementDocument measurement)
    {
        var data = FromDocument(MeasurementDataDocument(parent, measurement)).SelectedMeasurement.Data;
        ModalTesting.Core.Signals.SignalTransferInput? transfer = null;
        if (measurement.SignalTransfer is { } d)
        {
            if (d.Source is null || d.Conversion != ModalTesting.Core.Signals.SignalTransferInput.Conversion || d.Densities is null || d.Densities.Any(b => b is null))
                throw new FormatException("连续 H1 算法或谱数据无效。");
            var spectrum = new ModalTesting.Core.Signals.SignalTransferSpectrum(d.Source,
                d.Densities.Select(b => new ModalTesting.Core.Acquisition.SpectralDensity(b.Force, b.Response, new(b.CrossReal, b.CrossImaginary))));
            if (spectrum.AlgorithmId != d.Algorithm || spectrum.Fingerprint != d.Fingerprint) throw new FormatException("H1 算法、来源或谱数据指纹不一致。");
            transfer = new(spectrum, d.MinimumHz, d.MaximumHz);
        }
        var advanced = measurement.AdvancedModal is { } saved ? RestoreAdvanced(saved, data.Frf, transfer) : null;
        return new(data.Frf, data.Fit, data.View, data.Acquisition, data.SpectralOptions, data.Spectra, data.SpectralFit, data.MultiMode, transfer, advanced);
    }
    private static AdvancedModalDocument? ToDocument(AdvancedModalResult? result) => result is null ? null : new(
        result.AlgorithmId, result.SourceFingerprint, result.Options, result.Orders.ToArray(), result.Selected.ToArray(), result.UpperResidual, result.LowerResidual, result.Refinement?.Data, result.CandidateReview?.Data, result.RefinementAdopted, result.RealModal?.Data, result.CurrentResult);
    private static AdvancedModalResult RestoreAdvanced(AdvancedModalDocument d, FrequencyResponse? input, ModalTesting.Core.Signals.SignalTransferInput? transfer)
    {
        if (input is null || d.Options is null || d.Algorithm != d.Options.AlgorithmId || d.Orders is null || d.Residues is null)
            throw new FormatException("高级识别算法或输入不完整。");
        var result = new AdvancedModalResult(input, d.Options, d.Orders, d.Residues, d.UpperResidual, d.LowerResidual, d.Refinement, transfer, d.CandidateReview, d.RefinementAdopted, d.RealModal, d.CurrentResult);
        if (result.SourceFingerprint != d.SourceFingerprint) throw new FormatException("高级识别来源校验不一致。");
        return result;
    }
}
