using ModalTesting.Core.Models;
namespace ModalTesting.Storage.Projects;

public sealed partial class ProjectStore
{
    private static bool HasInitialSettings(ProjectDocument d)
    {
        static bool Joint(JointFitDocument? fit) => fit?.SearchSettings is not null;
        static bool Multi(MultiModeDocument? fit) => Joint(fit?.Fit) || fit?.Assessment?.Trials?.Any(t => Joint(t?.Fit)) == true;
        static bool Measurement(MeasurementDocument? m) => m?.Fit?.SearchSettings is not null || m?.SpectralFit?.Fit?.SearchSettings is not null ||
            Multi(m?.MultiMode) || m?.AdvancedModal?.Options?.DampingRange is not null;
        return d.Fit?.SearchSettings is not null || d.SpectralFit?.Fit?.SearchSettings is not null || Multi(d.MultiMode) ||
            d.SharedModal?.SearchSettings is not null || d.AdvancedSharedModal?.Options?.DampingRange is not null || d.Polyreference?.Options?.DampingRange is not null || d.Polyreference?.RealModal?.Algorithm == MatrixRealModalFit.BoundedAlgorithm ||
            d.Measurements?.Any(Measurement) == true || d.AnalysisVersions?.Any(v => v?.Measurements?.Any(Measurement) == true ||
                v?.Shared?.Options?.DampingRange is not null || v?.Polyreference?.Options?.DampingRange is not null || v?.Polyreference?.RealModal?.Algorithm == MatrixRealModalFit.BoundedAlgorithm) == true;
    }
}
