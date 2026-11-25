using ModalTesting.Core.Models;

namespace ModalTesting.Storage.Projects;
public sealed partial class ProjectStore
{
    private static AnalysisVersionDocument ToDocument(ModalAnalysisVersion version)
    {
        var d = ToDocument(version.Snapshot);
        return new(version.Id, version.Name, version.CreatedUtc, d.Measurements!.Select(m => m with { Spectral = null }).ToArray(), d.Polyreference, d.AdvancedSharedModal, version.IsSingle ? version.Snapshot.SelectedMeasurement.Definition.Id : null);
    }
    private static IReadOnlyList<ModalAnalysisVersion> RestoreVersions(ProjectDocument parent)
    {
        var docs = parent.AnalysisVersions ?? [];
        if (parent.Version < 31 && docs.Any(v => v?.Measurements?.Any(m => m?.AdvancedModal?.RefinementAdopted == true) == true))
            throw new FormatException("旧工程版本不能包含单响应历史版本的精修采用状态。");
        if (docs.Length > ModalAnalysisVersion.MaximumCount || docs.Any(v => v is null || v.Measurements is not { Length: > 0 } ||
            v.Measurements.Any(m => m is null || m.Frf is null || m.Fit is not null || m.Acquisition is not null || m.Spectral is not null || m.SpectralFit is not null || m.MultiMode is not null || (v.SingleMeasurementId is null && m.AdvancedModal is not null)) ||
            v.SingleMeasurementId is { } id && (parent.Version<30 || v.Measurements.Length!=1 || v.Measurements[0].Id!=id || v.Measurements[0].AdvancedModal is null)))
            throw new FormatException("命名分析版本数量或输入快照无效。");
        return ModalAnalysisVersion.Validate(docs.Select(d =>
        {
            var snapshot = FromDocument(new ProjectDocument(Format, FormatVersion, parent.ApplicationVersion, parent.SavedUtc, null, null, null, null, null,
                Measurements: d.Measurements, SelectedMeasurementId: d.Measurements[0].Id, AdvancedSharedModal: d.Shared, Polyreference: d.Polyreference));
            return new ModalAnalysisVersion(d.Id, d.Name, d.CreatedUtc, snapshot.Measurements, snapshot.Polyreference, snapshot.AdvancedSharedModal, d.SingleMeasurementId);
        }));
    }
    // Rebind validated saved parameters to the current immutable FRF objects; no numerical fitting.
    public static ModalProject MaterializeVersion(ModalAnalysisVersion version, IEnumerable<Measurement> current)
    {
        var items = current.ToArray();
        if (!version.MatchesInputs(items)) throw new ArgumentException("当前输入已改变或缺失；历史版本仍可查看和导出，不能直接替换当前分析。");
        var ids = version.Snapshot.Measurements.Select(m => m.Definition.Id).ToHashSet(); items = items.Where(m => ids.Contains(m.Definition.Id)).ToArray();
        if (version.Single is { } single)
        {
            var m=items.Single();var data=m.Data;
            var restored=RestoreAdvanced(ToDocument(single)!,data.Frf,data.SignalTransfer);
            var item=new Measurement(m.Definition,new(data.Frf,data.Fit,data.View,data.Acquisition,data.SpectralOptions,data.Spectra,data.SpectralFit,data.MultiMode,data.SignalTransfer,restored));
            return new([item],item.Definition.Id);
        }
        // Scientific inputs were compared above, excluding display names. Rebind the name-sensitive
        // working-result fingerprint only here; normal project loading keeps its strict validation.
        var shared = ToDocument(version.Snapshot.AdvancedSharedModal);
        if (shared is not null) shared = shared with { InputFingerprint = new AdvancedSharedModalInput(
            shared.MeasurementIds.Select(id => items.Single(m => m.Definition.Id == id)), shared.Options, true).Fingerprint };
        var poly = ToDocument(version.Snapshot.Polyreference);
        if (poly is not null)
        {
            var fingerprint = new FrfMatrixInput(items, poly.MinimumHz, poly.MaximumHz, true).Fingerprint;
            poly = poly with { InputFingerprint = fingerprint,
                RealModal = poly.RealModal is { } real ? real with { SourceFingerprint = fingerprint } : null };
        }
        return new(items, items[0].Definition.Id, advancedSharedModal: FromDocument(shared, items), polyreference: FromDocument(poly, items));
    }
}
