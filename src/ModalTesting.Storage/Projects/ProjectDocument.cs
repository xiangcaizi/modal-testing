using ModalTesting.Core.Models;

namespace ModalTesting.Storage.Projects;

// Dedicated wire records: domain getters and calculated SI values are never serialized implicitly.
internal sealed record ProjectDocument(string Format, int Version, string ApplicationVersion, DateTimeOffset SavedUtc,
    FrfDocument? Frf, CmpDocument? Cmp, FitDocument? Fit, FrfViewState? View, int? SelectedModeNumber);
internal sealed record SampleDocument(double FrequencyHz, double Real, double Imaginary);
internal sealed record FrfDocument(string Source, string Unit, UnitOrigin UnitOrigin, SampleDocument[] Samples);
internal sealed record ModeDocument(double FrequencyHz, double DampingRatio, double? Mass, double? Stiffness, double[] Shape);
internal sealed record CmpDocument(string Source, string Unit, UnitOrigin UnitOrigin, double[] Locations, ModeDocument[] Modes);
internal sealed record FitDocument(string Algorithm, double MinimumHz, double MaximumHz, double FrequencyHz,
    double DampingRatio, double Compliance, double BackgroundReal, double BackgroundImaginary,
    double RelativeError, double VariationError, SampleDocument[] Samples, string[] Warnings);
