using System.Globalization;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed record MeasurementChoice(Guid Id, string Name)
{
    public string DisplayLabel { get; init; } = Name;
}
public sealed record DirectionOption(MeasurementDirection Kind, string Label);
public sealed class MeasurementSetup
{
    public string Name { get; set; } = "";
    public string ResponsePoint { get; set; } = "";
    public string ExcitationPoint { get; set; } = "";
    public MeasurementDirection ResponseDirection { get; set; }
    public MeasurementDirection ExcitationDirection { get; set; }
    public string ResponseX { get; set; } = "";
    public string ResponseY { get; set; } = "";
    public string ResponseZ { get; set; } = "";
    public string ExcitationX { get; set; } = "";
    public string ExcitationY { get; set; } = "";
    public string ExcitationZ { get; set; } = "";
    private static double? Coordinate(string text) => string.IsNullOrWhiteSpace(text) ? null : double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    public MeasurementDefinition ToDefinition(Guid id) => new(id, Name.Trim(),
        new(ResponsePoint.Trim(), ResponseDirection, Coordinate(ResponseX), Coordinate(ResponseY), Coordinate(ResponseZ)),
        new(ExcitationPoint.Trim(), ExcitationDirection, Coordinate(ExcitationX), Coordinate(ExcitationY), Coordinate(ExcitationZ)));
    public static MeasurementSetup From(MeasurementDefinition d) => new()
    {
        Name = d.Name, ResponsePoint = d.Response.Code, ExcitationPoint = d.Excitation.Code,
        ResponseDirection = d.Response.Direction, ExcitationDirection = d.Excitation.Direction,
        ResponseX = Text(d.Response.XMetres), ResponseY = Text(d.Response.YMetres), ResponseZ = Text(d.Response.ZMetres),
        ExcitationX = Text(d.Excitation.XMetres), ExcitationY = Text(d.Excitation.YMetres), ExcitationZ = Text(d.Excitation.ZMetres)
    };
    private static string Text(double? value) => value?.ToString("G", CultureInfo.InvariantCulture) ?? "";
}

public sealed partial class MainWindowViewModel
{
    private readonly List<Measurement> measurements = [];
    private MeasurementChoice? selectedMeasurement;
    private bool refreshingMeasurements;
    private sealed record MeasurementDrafts(MeasurementSetup Metadata, AcquisitionSetup Acquisition,
        Dictionary<(MultiModeSource Source, AnalysisFitKind Method), AnalysisDraft> Analysis, MultiSourceOption Source, AnalysisMethodOption Method, CurveOption Curve,
        SingleIdentificationDrafts Identification, RefinementDrafts Refinements);
    private readonly Dictionary<Guid, MeasurementDrafts> measurementDrafts = [];
    public IReadOnlyList<MeasurementChoice> Measurements { get; private set; } = [];
    public MeasurementChoice? SelectedMeasurement
    {
        get => selectedMeasurement;
        set { if (!IsBusy && !refreshingMeasurements && value is not null && Measurements.Contains(value) && value.Id != selectedMeasurement?.Id) SwitchMeasurement(value.Id); }
    }
    public MeasurementSetup MeasurementSetup { get; private set; } = new();
    public MeasurementDefinition? CurrentMeasurement => selectedMeasurement is null ? null : measurements.Single(m => m.Definition.Id == selectedMeasurement.Id).Definition;
    public IReadOnlyList<DirectionOption> MeasurementDirections { get; } = [new(MeasurementDirection.Unknown, "未设置"),
        new(MeasurementDirection.PositiveX, "+X"), new(MeasurementDirection.NegativeX, "−X"), new(MeasurementDirection.PositiveY, "+Y"),
        new(MeasurementDirection.NegativeY, "−Y"), new(MeasurementDirection.PositiveZ, "+Z"), new(MeasurementDirection.NegativeZ, "−Z")];
    public string MeasurementSummary => SelectedMeasurement?.DisplayLabel ?? "";
    public string MeasurementIdentity => CurrentMeasurement is { } d ? $"频响项 ID：{d.Id}" : "";
    public bool CanDeleteMeasurement => !IsBusy && selectedMeasurement is not null;
    private string PointText(MeasurementPoint p) => $"{(p.Code.Length == 0 ? "未设置" : p.Code)} {MeasurementDirections.Single(d => d.Kind == p.Direction).Label}";
    public RelayCommand AddMeasurementCommand { get; private set; } = null!;
    public RelayCommand ApplyMeasurementCommand { get; private set; } = null!;
    public RelayCommand EditMeasurementCommand { get; private set; } = null!;

    private void InitializeMeasurements()
    {
        AddMeasurementCommand = new(() => AddMeasurement(), () => !IsBusy && measurements.Count < ModalProject.MaximumMeasurements);
        ApplyMeasurementCommand = new(() => ApplyMeasurement(), () => !IsBusy);
        EditMeasurementCommand = new(() => SelectedTab = 0, () => !IsBusy);
        var first = new Measurement(MeasurementDefinition.Unspecified(), new()); measurements.Add(first);
        RefreshMeasurements(first.Definition.Id); MeasurementSetup = MeasurementSetup.From(first.Definition);
    }
    private MeasurementData CaptureMeasurementData() => new(Data, FitResult,
        Data is null ? null : new FrfViewState(appliedMinimum, appliedMaximum, SelectedCurve.Kind),
        new AcquisitionSession(acquisitionSettings, impacts), spectralOptions, spectra, SpectralFit, MultiMode, CurrentSignalTransfer, AdvancedModal);
    private void CommitCurrentMeasurement()
    {
        if (CurrentMeasurement is not { } d) return;
        measurements[measurements.FindIndex(m => m.Definition.Id == d.Id)] = new(d, CaptureMeasurementData());
        measurementDrafts[d.Id] = new(MeasurementSetup, Setup,
            analysisDrafts.ToDictionary(p => p.Key, p => new AnalysisDraft(p.Value.Minimum, p.Value.Maximum) { Seeds = p.Value.Seeds, SearchSettings = p.Value.SearchSettings }),
            analysisSource, analysisMethod, analysisCurve, CaptureSingleIdentificationDrafts(), CaptureRefinementDrafts());
    }
    public bool AddMeasurement()
    {
        if (IsBusy || measurements.Count >= ModalProject.MaximumMeasurements) return false;
        SetModalWorkflow(true); CommitCurrentMeasurement(); AddEmptyMeasurement(); MarkProjectChanged(); SelectedTab = 0;
        StatusText = "已新增空白频响项；填写测点信息后可导入 FRF 或关联信号后处理结果。"; return true;
    }
    public bool DeleteCurrentMeasurement(Func<string, bool> confirm)
    {
        ArgumentNullException.ThrowIfNull(confirm);
        if (!CanDeleteMeasurement || CurrentMeasurement is not { } current) return false;
        var linkedEdges = structure.Edges.Count(e => e.Start == current.Id || e.End == current.Id);
        var usedBySharedFit = SharedModal?.Input.Channels.Any(c => c.Definition.Id == current.Id) == true || AdvancedSharedModal?.Input.Channels.Any(c=>c.Definition.Id==current.Id)==true;
        var usedByCmif = Cmif?.Input.Measurements.Any(m=>m.Definition.Id==current.Id)==true;
        var usedByPoly = Polyreference?.Scan.Input.Measurements.Any(m => m.Definition.Id == current.Id) == true;
        var message = $"删除频响项“{current.Name}”？\n\n此项的测点信息、FRF、敲击记录和拟合结果将从工程中移除。" +
            (linkedEdges > 0 ? $"\n同时移除关联的 {linkedEdges} 条结构连线。" : "") +
            (usedBySharedFit ? "\n包含此项的共同模态结果将清除，需要重新拟合。" : "") +
            (usedByCmif ? "\n包含此项的 CMIF 结果将清除，需要重新计算。" : "") +
            (usedByPoly ? "\n包含此项的多参考 pLSCF 扫描与重构将清除。" : "") +
            (measurements.Count == 1 ? "\n这是最后一个频响项，删除后将建立一个空白项。" : "") +
            "\n\n原始信号文件和工程信号记录保留。此操作不能撤销；请保存工程以保留删除结果。";
        if (!confirm(message)) return false;
        // A modal confirmation pumps the dispatcher; never apply it to a new selection or a busy operation.
        if (!CanDeleteMeasurement || CurrentMeasurement?.Id != current.Id) return false;
        var index = measurements.FindIndex(m => m.Definition.Id == current.Id);
        PauseStructureAnimation();
        structure = new StructureGeometry(structure.Edges.Where(e => e.Start != current.Id && e.End != current.Id));
        measurements.RemoveAt(index);
        measurementDrafts.Remove(current.Id);
        if (measurements.Count == 0) AddEmptyMeasurement();
        else LoadMeasurement(measurements[Math.Min(index, measurements.Count - 1)]);
        MarkProjectChanged(); SelectedTab = 0; ErrorMessage = "";
        StatusText = $"已删除“{current.Name}”，当前为“{CurrentMeasurement!.Name}”。" +
            (usedBySharedFit ? "相关共同模态结果已清除，请重新拟合。" : "") + (usedByCmif ? "相关 CMIF 已清除。" : "") + (usedByPoly ? "相关多参考 pLSCF 已清除。" : "") + "保存工程以保留此更改。";
        return true;
    }
    private void AddEmptyMeasurement()
    {
        var number = 1;
        while (measurements.Any(m => m.Definition.Name.Equals($"测量 {number}", StringComparison.OrdinalIgnoreCase))) number++;
        var item = new Measurement(MeasurementDefinition.Unspecified($"测量 {number}"), new()); measurements.Add(item);
        LoadMeasurement(item);
    }
    private void PrepareFrfImport()
    {
        if (Data is null) return;
        if (measurements.Count >= ModalProject.MaximumMeasurements) throw new ArgumentException("频响项已达 128 个上限，请新建工程。");
        CommitCurrentMeasurement(); AddEmptyMeasurement();
    }
    private void SwitchMeasurement(Guid id)
    {
        var tab = SelectedTab; CommitCurrentMeasurement(); LoadMeasurement(measurements.Single(m => m.Definition.Id == id)); SelectedTab = tab;
        MarkProjectChanged(); StatusText = $"已切换至 {CurrentMeasurement!.Name}，各频响项的数据和结果独立保留。";
    }
    private void LoadMeasurement(Measurement measurement)
    {
        var wasRestoring = restoringProject; restoringProject = true;
        try
        {
            RefreshMeasurements(measurement.Definition.Id);
            RestoreMeasurementData(measurement.Data);
            MeasurementSetup = MeasurementSetup.From(measurement.Definition);
            if (measurementDrafts.TryGetValue(measurement.Definition.Id, out var draft))
            {
                MeasurementSetup = draft.Metadata; Setup = draft.Acquisition;
                analysisDrafts.Clear();
                foreach (var p in draft.Analysis) analysisDrafts[p.Key] = p.Value;
                analysisSource = draft.Source; analysisMethod = draft.Method; analysisCurve = draft.Curve;
                NotifyAnalysisDraft(); Changed(nameof(AnalysisCurve)); RefreshAnalysisInput(); RefreshAnalysisState();
                RestoreSingleIdentificationDrafts(draft.Identification);
                RestoreRefinementDrafts(draft.Refinements);
            }
            Changed(nameof(MeasurementSetup)); Changed(nameof(Setup)); ErrorMessage = ""; RefreshProjectState();
        }
        finally { restoringProject = wasRestoring; }
    }
    public bool ApplyMeasurement()
    {
        if (IsBusy || CurrentMeasurement is not { } current) return false;
        try
        {
            var definition = MeasurementSetup.ToDefinition(current.Id);
            if (measurements.Any(m => m.Definition.Id != current.Id && m.Definition.Name.Equals(definition.Name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("频响项名称已存在，请使用不同名称。");
            _ = Structure.Nodes(measurements.Select(m => m.Definition.Id == current.Id ? new Measurement(definition, m.Data) : m));
            CommitCurrentMeasurement();
            var index = measurements.FindIndex(m => m.Definition.Id == current.Id);
            measurements[index] = new(definition, measurements[index].Data);
            RefreshMeasurements(current.Id); MarkProjectChanged(); ErrorMessage = "";
            RefreshAnalysisState(); NotifySingleModalCurrent();Changed(nameof(RealEquivalentParameters));Changed(nameof(RealModalInterpretation));
            StatusText = "已保存测点信息。方向仅记录测量约定，不翻转曲线；采集记录中的原始通道信息保持原样。"; return true;
        }
        catch (Exception error) when (error is ArgumentException or FormatException or OverflowException)
        { ErrorMessage = "无法应用测点信息：" + error.Message; return false; }
    }
    private void RefreshMeasurements(Guid selectedId)
    {
        refreshingMeasurements = true;
        try
        {
            Measurements = measurements.Select(m => new MeasurementChoice(m.Definition.Id, m.Definition.Name)
            { DisplayLabel = MeasurementDisplayLabel(m) }).ToArray();
            // Let the selector discard its old items before publishing the new selection.
            // Otherwise a reentrant selection transfer can leave its displayed text empty.
            Changed(nameof(Measurements));
            selectedMeasurement = Measurements.Single(m => m.Id == selectedId);
            foreach (var name in new[] { nameof(SelectedMeasurement), nameof(CurrentMeasurement), nameof(MeasurementSummary), nameof(MeasurementIdentity) }) Changed(name);
        }
        finally { refreshingMeasurements = false; }
        RefreshMeasurementCommands();
        // Shared candidates refresh after the selected item's data has been restored.
        // Refreshing here would temporarily pair the new ID with the previous input.
    }
    private void RefreshMeasurementCommands()
    { Changed(nameof(CanDeleteMeasurement)); AddMeasurementCommand?.Refresh(); ApplyMeasurementCommand?.Refresh(); EditMeasurementCommand?.Refresh(); }

    private string MeasurementDisplayLabel(Measurement measurement)
    {
        if (measurement.Data.SignalTransfer is not { } transfer) return measurement.Definition.Name;
        var source = transfer.Spectrum.Source;
        var record = ProjectSignalRecords.FirstOrDefault(r => r.Value.Record.Id == source.Header.Id)?.Value;
        var title = record is null ? source.Header.StartedUtc.ToLocalTime().ToString("MM-dd HH:mm:ss")
            : string.IsNullOrWhiteSpace(record.Name) ? System.IO.Path.GetFileNameWithoutExtension(record.Record.Path) : record.Name;
        if (title.EndsWith(".mtsignal", StringComparison.OrdinalIgnoreCase)) title = title[..^9];
        var automaticName = "H1 · " + source.Header.Channels[source.ResponseChannel].Name;
        var name = measurement.Definition.Name;
        var prefix = name == automaticName || name.StartsWith(automaticName + " (", StringComparison.Ordinal) ? "" : name + " · ";
        return $"{prefix}{title} · {SignalChannelLabel(source.Header, source.ResponseChannel)}";
    }

    internal static string SignalChannelLabel(ModalTesting.Core.Signals.SignalHeader header, int index)
    {
        var channel = header.Channels[index];
        var sensor = header.Configuration?.ForPhysicalChannel(channel.PhysicalChannel).Sensor;
        var label = sensor is null || string.IsNullOrWhiteSpace(sensor.Name) ? channel.Name : sensor.Name;
        if (sensor is not null && sensor.Component is { Length: > 0 } component && component != "单轴" && !label.EndsWith(component, StringComparison.OrdinalIgnoreCase))
            label += " " + component;
        return $"{label} · {channel.PhysicalChannel}";
    }
}
