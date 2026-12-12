using ModalTesting.Core.Models;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.Storage.Projects;

// Dedicated wire records: domain getters and calculated SI values are never serialized implicitly.
internal sealed record ProjectDocument(string Format, int Version, string ApplicationVersion, DateTimeOffset SavedUtc,
    FrfDocument? Frf, CmpDocument? Cmp, FitDocument? Fit, FrfViewState? View, int? SelectedModeNumber,
    AcquisitionDocument? Acquisition = null, SpectralDocument? Spectral = null, RawVoltageDocument? RawVoltage = null,
    SpectralFitDocument? SpectralFit = null, MultiModeDocument? MultiMode = null,
    MeasurementDocument[]? Measurements = null, Guid? SelectedMeasurementId = null, SharedModalDocument? SharedModal = null, StructureDocument? Structure = null,
    ModalTesting.Core.Signals.SignalSetup? SignalSetup = null, ProjectSignalsDocument? Signals = null,
    ModalTesting.Core.Signals.SignalSensorCatalog? SignalSensors = null, WorkbenchDocument? Workbench = null, AdvancedSharedModalDocument? AdvancedSharedModal = null, CmifDocument? Cmif = null, PolyreferenceDocument? Polyreference = null, AnalysisVersionDocument[]? AnalysisVersions = null);
internal sealed record ProjectSignalsDocument(Guid? ActiveId, ModalTesting.Core.Signals.ProjectSignalRecord[] Records);
internal sealed record StructureDocument(string Format, StructureEdge[] Edges);
internal sealed record JointModeDocument(double FrequencyHz, double DampingRatio, double StaticCompliance);
internal sealed record JointFitDocument(string Algorithm, double MinimumHz, double MaximumHz, double[] InitialFrequencies,
    JointModeDocument[] Modes, double BackgroundReal, double BackgroundImaginary, LocalModalSearchSettings? SearchSettings = null);
internal sealed record MultiModeDocument(MultiModeSource Source, string? Conversion, string SourceFingerprint, JointFitDocument Fit,
    JointAssessmentDocument? Assessment = null);
internal sealed record JointAssessmentDocument(string Algorithm, string? CandidateAlgorithm, bool AutomaticSeeds, JointTrialDocument[] Trials);
internal sealed record JointTrialDocument(JointTrialKind Kind, JointFitDocument? Fit, string? Failure);
internal sealed record SpectralFitDocument(string Conversion, string SourceFingerprint, FitDocument Fit);
internal sealed record SampleDocument(double FrequencyHz, double Real, double Imaginary);
internal sealed record FrfDocument(string Source, string Unit, UnitOrigin UnitOrigin, SampleDocument[] Samples);
internal sealed record ModeDocument(double FrequencyHz, double DampingRatio, double? Mass, double? Stiffness, double[] Shape);
internal sealed record CmpDocument(string Source, string Unit, UnitOrigin UnitOrigin, double[] Locations, ModeDocument[] Modes);
internal sealed record FitDocument(string Algorithm, double MinimumHz, double MaximumHz, double FrequencyHz,
    double DampingRatio, double Compliance, double BackgroundReal, double BackgroundImaginary,
    double RelativeError, double VariationError, SampleDocument[] Samples, string[] Warnings, LocalModalSearchSettings? SearchSettings = null);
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
internal sealed record VoltageDeviceDocument(string Name, string Product, string SerialNumber, bool IsSimulated, string[] InputChannels);
internal sealed record VoltageInputDocument(string PhysicalChannel, InputCoupling Coupling, double RangeVolts, double ExcitationAmps);
internal sealed record VoltageCaptureDocument(string DeviceName, VoltageInputDocument Channel1, VoltageInputDocument Channel2,
    double RequestedRateHz, int SampleCount);
internal sealed record RawVoltageSampleDocument(double Channel1Volts, double Channel2Volts);
internal sealed record RawVoltageDocument(Guid Id, DateTimeOffset CompletedUtc, VoltageDeviceDocument Device,
    VoltageCaptureDocument Settings, double ActualRateHz, RawVoltageSampleDocument[] Samples);

internal sealed record MeasurementDocument(Guid Id, string Name, MeasurementPoint Response, MeasurementPoint Excitation,
    FrfDocument? Frf, FitDocument? Fit, FrfViewState? View, AcquisitionDocument? Acquisition,
    SpectralDocument? Spectral, SpectralFitDocument? SpectralFit, MultiModeDocument? MultiMode, SignalTransferDocument? SignalTransfer = null,
    AdvancedModalDocument? AdvancedModal = null);
internal sealed record AdvancedModalDocument(string Algorithm, string SourceFingerprint, ModalScanOptions Options,
    ModalOrderResult[] Orders, ModalResidue[] Residues, double UpperResidual, double LowerResidual, SharedRefinementData? Refinement = null, SingleCandidateReviewData? CandidateReview = null, bool RefinementAdopted = false, RealModalFitData? RealModal = null, SingleModalResultKind? CurrentResult = null);

internal sealed record SignalTransferDocument(string Algorithm, string Conversion, string Fingerprint,
    ModalTesting.Core.Signals.SignalTransferSource Source, SpectralDensityDocument[] Densities, double MinimumHz, double MaximumHz);

internal sealed record SharedModalDocument(string Algorithm, string Normalization, MultiModeSource Source, bool ReferenceConfirmed,
    Guid[] MeasurementIds, string InputFingerprint, double MinimumHz, double MaximumHz, double[] InitialFrequencies,
    SharedPoleDocument[] Modes, SharedChannelDocument[] Channels, LocalModalSearchSettings? SearchSettings = null);
internal sealed record SharedPoleDocument(double FrequencyHz, double DampingRatio);
internal sealed record SharedChannelDocument(Guid MeasurementId, double[] Coefficients, double BackgroundReal, double BackgroundImaginary);

internal sealed record AdvancedSharedModalDocument(string Algorithm, bool ReferenceConfirmed, Guid[] MeasurementIds, string InputFingerprint, ModalScanOptions Options, ModalOrderResult[] Orders, AdvancedSharedChannelDocument[] Channels, SharedConsistencyDocument? Consistency = null, SharedRefinementData? Refinement = null, CommonModalResultKind? CurrentResult = null, SharedRefinementData? RealRefinement = null);
internal sealed record AdvancedSharedChannelDocument(Guid MeasurementId, ModalResidue[] Residues, double UpperResidual, double LowerResidual);

internal sealed record SharedConsistencyDocument(string Algorithm, SharedConsistencyOptions Options, SharedOrderEstimateDocument[] Estimates);
internal sealed record SharedOrderEstimateDocument(int Order, string? Failure, AdvancedSharedChannelDocument[] Channels);

internal sealed record CmifDocument(string Algorithm, Guid[] MeasurementIds, double MinimumHz, double MaximumHz, bool ConditionsConfirmed, string InputFingerprint, double[][] SingularValues);
internal sealed record ComplexDocument(double Real, double Imaginary);
internal sealed record PolyreferenceDocument(string Algorithm, Guid[] MeasurementIds, double MinimumHz, double MaximumHz, bool ConditionsConfirmed,
    string InputFingerprint, PolyreferenceScanOptions Options, double ReferenceSingularRatio, PolyreferenceOrderDocument[] Orders, PolyreferenceFitDocument? Reconstruction, MatrixRealModalData? RealModal = null, CommonModalResultKind? CurrentResult = null);
internal sealed record PolyreferenceOrderDocument(int Degree, int CompanionDimension, int EffectiveRank, double? EquationRelativeError, string? Failure, PolyreferencePoleDocument[] Poles);
internal sealed record PolyreferencePoleDocument(int Degree, int Index, double FrequencyHz, double DampingRatio, ComplexDocument[] Participation, double EigenpairResidual, bool RepeatedCluster,
    int? PreviousIndex, double? FrequencyChange, double? DampingChange, double? ParticipationMac, int StableTransitions);
internal sealed record PolyreferenceFitDocument(string[] SelectedKeys, ComplexDocument[][] Components, double[] UpperResiduals, double[] LowerResiduals);

internal sealed record AnalysisVersionDocument(Guid Id, string Name, DateTimeOffset CreatedUtc, MeasurementDocument[] Measurements, PolyreferenceDocument? Polyreference, AdvancedSharedModalDocument? Shared, Guid? SingleMeasurementId = null);
