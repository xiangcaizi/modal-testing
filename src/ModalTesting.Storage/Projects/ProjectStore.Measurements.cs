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
                d.Frf, d.Fit, d.View, d.Acquisition, d.Spectral, d.SpectralFit, d.MultiMode);
        }).ToArray();
        return global with { Version = FormatVersion, Frf = null, Fit = null, View = null, Acquisition = null,
            Spectral = null, SpectralFit = null, MultiMode = null, Measurements = measurements, SelectedMeasurementId = project.SelectedMeasurementId, SharedModal = ToDocument(project.SharedModal),
            Structure = project.Structure.Edges.Count == 0 ? null : new(StructureGeometry.Format, project.Structure.Edges.ToArray()), SignalSetup = project.SignalSetup,
            Signals = project.Signals is null ? null : new(project.Signals.ActiveId, project.Signals.Records.ToArray()),
            SignalSensors = project.SignalSensors.Components.Count == 0 ? null : project.SignalSensors };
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
            _ = new MeasurementDefinition(m.Id, m.Name, m.Response, m.Excitation);
            ValidateDocument(MeasurementDataDocument(document, m));
        }
    }

    private static ModalProject FromMeasurements(ProjectDocument document)
    {
        var global = FromDocument(document with { Version = 7, Measurements = null, SelectedMeasurementId = null, SharedModal = null, Structure = null, SignalSetup = null, Signals = null, SignalSensors = null });
        var items = document.Measurements!.Select(m => new Measurement(
            new MeasurementDefinition(m.Id, m.Name, m.Response, m.Excitation),
            FromDocument(MeasurementDataDocument(document, m)).SelectedMeasurement.Data)).ToArray();
        return new ModalProject(items, document.SelectedMeasurementId!.Value, global.Cmp, global.SelectedModeNumber, global.VoltageRecord, FromDocument(document.SharedModal, items), document.Structure is null ? null : new StructureGeometry(document.Structure.Edges), document.SignalSetup,
            document.Signals is null ? null : new(document.Signals.ActiveId, document.Signals.Records), document.SignalSensors);
    }
}
