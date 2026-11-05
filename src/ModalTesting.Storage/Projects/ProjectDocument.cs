using ModalTesting.Core.Models;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.Storage.Projects;

// Dedicated wire records: domain getters and calculated SI values are never serialized implicitly.
internal sealed record ProjectDocument(string Format, int Version, string ApplicationVersion, DateTimeOffset SavedUtc,
    FrfDocument? Frf, CmpDocument? Cmp, FitDocument? Fit, FrfViewState? View, int? SelectedModeNumber,
    AcquisitionDocument? Acquisition = null, SpectralDocument? Spectral = null);
internal sealed record SampleDocument(double FrequencyHz, double Real, double Imaginary);
internal sealed record FrfDocument(string Source, string Unit, UnitOrigin UnitOrigin, SampleDocument[] Samples);
internal sealed record ModeDocument(double FrequencyHz, double DampingRatio, double? Mass, double? Stiffness, double[] Shape);
internal sealed record CmpDocument(string Source, string Unit, UnitOrigin UnitOrigin, double[] Locations, ModeDocument[] Modes);
internal sealed record FitDocument(string Algorithm, double MinimumHz, double MaximumHz, double FrequencyHz,
    double DampingRatio, double Compliance, double BackgroundReal, double BackgroundImaginary,
    double RelativeError, double VariationError, SampleDocument[] Samples, string[] Warnings);
internal sealed record ChannelDocument(string Name, string Point, string Direction, SignalQuantity Quantity, double VoltsPerUnit, double RangeVolts);
internal sealed record SettingsDocument(int SampleRateHz, int SampleCount, int PreTriggerSamples, double TriggerNewtons,
    ChannelDocument Force, ChannelDocument Response);
internal sealed record VoltageDocument(double ForceVolts, double ResponseVolts);
internal sealed record ImpactDocument(Guid Id, DateTimeOffset CapturedUtc, CaptureOrigin Origin, string Source,
    SettingsDocument Settings, long StartSample, VoltageDocument[] Samples, ImpactDecision Decision, string Reason);
internal sealed record AcquisitionDocument(SettingsDocument Settings, ImpactDocument[] Records);
internal sealed record SpectralDocument(SpectralWindow Window, bool RemovePreTriggerMean, SpectralResultDocument? Result);
internal sealed record SpectralResultDocument(string Algorithm, string InputFingerprint, Guid[] RecordIds, SpectralDensityDocument[] Bins);
internal sealed record SpectralDensityDocument(double Force, double Response, double CrossReal, double CrossImaginary);
