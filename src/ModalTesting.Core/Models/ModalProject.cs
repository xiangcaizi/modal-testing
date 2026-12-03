using ModalTesting.Core.Acquisition;

namespace ModalTesting.Core.Models;

public enum CurveKind { Magnitude, Phase, Real, Imaginary }
public sealed record FrfViewState(double MinimumHz, double MaximumHz, CurveKind Curve);

/// <summary>Immutable measurement collection. Legacy getters refer only to the selected measurement.</summary>
public sealed class ModalProject
{
    public const int MaximumMeasurements = 128;

    public ModalProject(FrequencyResponse? frf, ModalParameters? cmp, SingleModeFitResult? fit,
        FrfViewState? view, int? selectedModeNumber, AcquisitionSession? acquisition = null,
        SpectralOptions? spectralOptions = null, SpectralAnalysis? spectra = null, VoltageRecord? voltageRecord = null,
        SpectralModeFit? spectralFit = null, MultiModeAnalysis? multiMode = null)
        : this(new Measurement(MeasurementDefinition.Unspecified(), new MeasurementData(frf, fit, view,
            acquisition, spectralOptions, spectra, spectralFit, multiMode)), cmp, selectedModeNumber, voltageRecord) { }

    private ModalProject(Measurement measurement, ModalParameters? cmp, int? selectedModeNumber, VoltageRecord? voltageRecord)
        : this([measurement], measurement.Definition.Id, cmp, selectedModeNumber, voltageRecord) { }

    public ModalProject(IEnumerable<Measurement> measurements, Guid selectedMeasurementId,
        ModalParameters? cmp = null, int? selectedModeNumber = null, VoltageRecord? voltageRecord = null, SharedModalResult? sharedModal = null, StructureGeometry? structure = null,
        ModalTesting.Core.Signals.SignalSetup? signalSetup = null, ModalTesting.Core.Signals.ProjectSignals? signals = null,
        ModalTesting.Core.Signals.SignalSensorCatalog? signalSensors = null, ModalTesting.Core.Signals.ProjectWorkbenchState? workbench = null, AdvancedSharedModalResult? advancedSharedModal = null, CmifResult? cmif = null, PolyreferenceAnalysis? polyreference = null, IEnumerable<ModalAnalysisVersion>? analysisVersions = null)
    {
        ArgumentNullException.ThrowIfNull(measurements);
        var items = measurements.Take(MaximumMeasurements + 1).ToArray();
        if (items.Length is < 1 or > MaximumMeasurements || items.Any(m => m is null))
            throw new ArgumentException($"工程需要 1—{MaximumMeasurements} 个测量项。");
        if (items.Select(m => m.Definition.Id).Distinct().Count() != items.Length ||
            items.Select(m => m.Definition.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Length)
            throw new ArgumentException("测量项 ID 和名称必须唯一。");
        SelectedMeasurementId = selectedMeasurementId;
        SelectedMeasurement = items.SingleOrDefault(m => m.Definition.Id == SelectedMeasurementId)
            ?? throw new ArgumentException("选中的测量项不存在。");
        if (selectedModeNumber is { } number && (cmp is null || number < 1 || number > cmp.Modes.Count))
            throw new ArgumentException("选中阶次超出 CMP 范围。");
        if (sharedModal is not null && !sharedModal.Input.Matches(items)) throw new ArgumentException("共同模态结果与工程测点或输入不一致。");
        Structure = structure ?? StructureGeometry.Empty;
        _ = Structure.Nodes(items);
        SharedModal = sharedModal;
        if (advancedSharedModal is not null && !advancedSharedModal.Input.Matches(items)) throw new ArgumentException("共享极点结果与工程测点或输入不一致。");
        AdvancedSharedModal = advancedSharedModal;
        if (cmif is not null && !cmif.Input.Matches(items)) throw new ArgumentException("CMIF 与工程频响或测点不一致。");
        Cmif = cmif;
        if (polyreference is not null && !polyreference.Scan.Input.Matches(items)) throw new ArgumentException("多参考识别与工程输入不一致。");
        Polyreference = polyreference;
        AnalysisVersions = ModalAnalysisVersion.Validate(analysisVersions);
        SignalSetup = signalSetup;
        SignalSensors = signalSensors ?? ModalTesting.Core.Signals.SignalSensorCatalog.FromSetup(signalSetup);
        SignalSensors.ValidateBindings(signalSetup);
        Signals = signals;
        workbench?.Validate(signals);
        if (workbench?.SingleAnalysis.Any(n => !items.Any(m => m.Definition.Id == n.MeasurementId)) == true)
            throw new ArgumentException("单条模态查看位置引用了不存在的频响项。");
        Workbench = workbench;
        Measurements = Array.AsReadOnly(items); Cmp = cmp; SelectedModeNumber = selectedModeNumber; VoltageRecord = voltageRecord;
    }

    public AdvancedSharedModalResult? AdvancedSharedModal { get; }
    public CmifResult? Cmif { get; }
    public PolyreferenceAnalysis? Polyreference { get; }
    public IReadOnlyList<ModalAnalysisVersion> AnalysisVersions { get; }
    public SharedModalResult? SharedModal { get; }
    public ModalTesting.Core.Signals.ProjectWorkbenchState? Workbench { get; }
    public ModalTesting.Core.Signals.SignalSetup? SignalSetup { get; }
    public ModalTesting.Core.Signals.ProjectSignals? Signals { get; }
    public ModalTesting.Core.Signals.SignalSensorCatalog SignalSensors { get; }
    public StructureGeometry Structure { get; }
    public IReadOnlyList<Measurement> Measurements { get; }
    public Guid SelectedMeasurementId { get; }
    public Measurement SelectedMeasurement { get; }
    public ModalParameters? Cmp { get; }
    public int? SelectedModeNumber { get; }
    public VoltageRecord? VoltageRecord { get; }
    public FrequencyResponse? Frf => SelectedMeasurement.Data.Frf;
    public SingleModeFitResult? Fit => SelectedMeasurement.Data.Fit;
    public FrfViewState? View => SelectedMeasurement.Data.View;
    public AcquisitionSession? Acquisition => SelectedMeasurement.Data.Acquisition;
    public SpectralOptions SpectralOptions => SelectedMeasurement.Data.SpectralOptions;
    public SpectralAnalysis? Spectra => SelectedMeasurement.Data.Spectra;
    public SpectralModeFit? SpectralFit => SelectedMeasurement.Data.SpectralFit;
    public MultiModeAnalysis? MultiMode => SelectedMeasurement.Data.MultiMode;
}
