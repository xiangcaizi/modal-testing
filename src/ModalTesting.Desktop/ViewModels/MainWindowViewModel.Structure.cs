using System.Diagnostics;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;
public sealed record StructureEdgeChoice(StructureEdge Edge, string Label);
public sealed record StructureViewOption(StructureProjection Kind, string Label);

public sealed partial class MainWindowViewModel
{
    private StructureGeometry structure = StructureGeometry.Empty;
    private bool structureInitialized, structureViewActive, structurePlaying;
    private MeasurementChoice? structureStart, structureEnd;
    private StructureEdgeChoice? selectedStructureEdge;
    private StructureViewOption structureView = new(StructureProjection.Isometric, "等轴测视图");
    private bool structureEditorExpanded = true;
    private double structureAmplitude = 15, structureSpeed = .5, structurePhase;
    private DispatcherTimer? structureTimer;
    private readonly Stopwatch structureClock = new();
    private TimeSpan lastStructureTick;
    private readonly List<(LineSeries Series, int Start, int End)> deformedLines = [];
    private ScatterSeries? deformedNodes;
    public StructureGeometry Structure => structure;
    public bool StructureEditorExpanded { get => structureEditorExpanded; set => Set(ref structureEditorExpanded, value); }
    public StructureModeScene? StructureScene { get; private set; }
    public PlotModel? StructurePlot { get; private set; }
    public IReadOnlyList<MeasurementChoice> StructurePoints { get; private set; } = [];
    public IReadOnlyList<StructureEdgeChoice> StructureEdges { get; private set; } = [];
    public IReadOnlyList<StructureViewOption> StructureViews { get; } = [new(StructureProjection.Isometric, "等轴测视图"), new(StructureProjection.XY, "XY 平面"), new(StructureProjection.XZ, "XZ 平面"), new(StructureProjection.YZ, "YZ 平面")];
    public MeasurementChoice? StructureStart { get => structureStart; set { if (!IsBusy && value is not null && StructurePoints.Contains(value) && Set(ref structureStart, value)) RefreshStructureCommands(); } }
    public MeasurementChoice? StructureEnd { get => structureEnd; set { if (!IsBusy && value is not null && StructurePoints.Contains(value) && Set(ref structureEnd, value)) RefreshStructureCommands(); } }
    public StructureEdgeChoice? SelectedStructureEdge { get => selectedStructureEdge; set { if (!IsBusy && (value is null || StructureEdges.Contains(value)) && Set(ref selectedStructureEdge, value)) RefreshStructureCommands(); } }
    public StructureViewOption StructureView { get => structureView; set { if (!IsBusy && value is not null && StructureViews.Contains(value) && Set(ref structureView, value)) RebuildStructurePlot(); } }
    public double StructureAmplitude { get => structureAmplitude; set { if (!IsBusy && double.IsFinite(value) && value is >= 0 and <= 50 && Set(ref structureAmplitude, value)) RebuildStructurePlot(); } }
    public double StructureSpeed { get => structureSpeed; set { if (!IsBusy && double.IsFinite(value) && value is >= .1 and <= 2 && Set(ref structureSpeed, value)) Changed(nameof(StructureDisplayNote)); } }
    public double StructurePhase { get => structurePhase; set { if (!IsBusy && double.IsFinite(value) && value is >= 0 and <= 360) { PauseStructureAnimation(); SetStructurePhase(value); } } }
    public bool StructurePlaying => structurePlaying;
    public bool CanAnimateStructure => !IsBusy && structureViewActive && SelectedTab == 8 && StructureScene is not null;
    public string StructurePlaybackLabel => structurePlaying ? "暂停" : "播放";
    public string StructureNotice { get; private set; } = "";
    public string StructureSummary => $"{StructureEdges.Count} 条明确连线 · {StructureScene?.Nodes.Count ?? structure.Edges.SelectMany(e => new[] { e.Start, e.End }).Distinct().Count()} 个连接测点";
    public string StructureDisplayNote => $"灰色虚线为原形，蓝色为显示变形。显示幅度 {structureAmplitude:G4}% × 结构跨度，播放 {structureSpeed:G3} 周/秒；仅用于观察相对形状，不表示实际位移或实际振动频率。" +
        (StructureScene is { } scene && ((scene.Axis == "Z" && structureView.Kind == StructureProjection.XY) || (scene.Axis == "Y" && structureView.Kind == StructureProjection.XZ) || (scene.Axis == "X" && structureView.Kind == StructureProjection.YZ)) ? $" 当前平面看不到 {scene.Axis} 方向变形，请切换其他平面或等轴测视图。" : "");
    public RelayCommand AddStructureEdgeCommand { get; private set; } = null!;
    public RelayCommand RemoveStructureEdgeCommand { get; private set; } = null!;
    public RelayCommand ClearStructureCommand { get; private set; } = null!;
    public RelayCommand PlayStructureCommand { get; private set; } = null!;
    public RelayCommand ResetStructurePhaseCommand { get; private set; } = null!;
    public RelayCommand ResetStructureViewCommand { get; private set; } = null!;
    private void InitializeStructure()
    {
        AddStructureEdgeCommand = new(() => AddStructureEdge(), () => !IsBusy && structureStart is not null && structureEnd is not null && structureStart.Id != structureEnd.Id);
        RemoveStructureEdgeCommand = new(() => { if (selectedStructureEdge is { } edge) ApplyStructure(new(structure.Edges.Where(e => e != edge.Edge))); }, () => !IsBusy && selectedStructureEdge is not null);
        ClearStructureCommand = new(() => ApplyStructure(StructureGeometry.Empty), () => !IsBusy && structure.Edges.Count > 0);
        PlayStructureCommand = new(() => { if (structurePlaying) PauseStructureAnimation(); else StartStructureAnimation(); }, () => CanAnimateStructure);
        ResetStructurePhaseCommand = new(() => StructurePhase = 0, () => !IsBusy && StructureScene is not null);
        ResetStructureViewCommand = new(() => { StructurePlot?.ResetAllAxes(); StructurePlot?.InvalidatePlot(false); }, () => StructurePlot is not null);
        structureInitialized = true; RefreshStructure();
    }
    public bool AddStructureEdge()
    {
        if (IsBusy || structureStart is null || structureEnd is null) return false;
        try
        {
            var candidate = new StructureGeometry([.. structure.Edges, new(structureStart.Id, structureEnd.Id)]);
            _ = candidate.Nodes(measurements); ApplyStructure(candidate); ErrorMessage = ""; StatusText = "已添加结构连线并保留共同模态结果。"; return true;
        }
        catch (ArgumentException error) { ErrorMessage = "无法添加连线：" + error.Message; return false; }
    }
    private void ApplyStructure(StructureGeometry value)
    {
        if (IsBusy) return;
        PauseStructureAnimation(); structure = value; MarkProjectChanged();
    }
    private void RestoreStructure(StructureGeometry value)
    {
        PauseStructureAnimation(); StructureEditorExpanded = value.Edges.Count == 0; structure = value; structurePhase = 0; structureAmplitude = 15; structureSpeed = .5; structureView = StructureViews[0];
        foreach (var name in new[] { nameof(StructurePhase), nameof(StructureAmplitude), nameof(StructureSpeed), nameof(StructureView) }) Changed(name);
        RefreshStructure(force: true);
    }
    private void RefreshStructure(bool force = false)
    {
        if (!structureInitialized || restoringProject && !force) return;
        PauseStructureAnimation(); structurePhase = 0; Changed(nameof(StructurePhase));
        var startId = structureStart?.Id; var endId = structureEnd?.Id; var edge = selectedStructureEdge?.Edge;
        StructurePoints = measurements.Select(m => new MeasurementChoice(m.Definition.Id, m.Definition.Name + " · " + PointText(m.Definition.Response))).ToArray();
        // Refresh item sources before selection values so WPF also refreshes the visible labels.
        Changed(nameof(StructurePoints));
        structureStart = StructurePoints.FirstOrDefault(p => p.Id == startId) ?? StructurePoints.FirstOrDefault();
        structureEnd = StructurePoints.FirstOrDefault(p => p.Id == endId) ?? StructurePoints.Skip(1).FirstOrDefault();
        StructureEdges = structure.Edges.Select(e => new StructureEdgeChoice(e, $"{StructurePoints.Single(p => p.Id == e.Start).Name} ↔ {StructurePoints.Single(p => p.Id == e.End).Name}")).ToArray();
        Changed(nameof(StructureEdges));
        selectedStructureEdge = StructureEdges.FirstOrDefault(e => e.Edge == edge) ?? StructureEdges.LastOrDefault();
        StructureScene = null;
        StructureNotice = structure.Edges.Count == 0 ? "先填写响应测点的三维坐标，再逐条添加实际连接关系。软件不根据编号自动连线。" : "仅显示原形；完成共同模态拟合后可显示变形。";
        if (structure.Edges.Count > 0 && SharedModal is { } result && selectedSharedMode is { } mode)
        {
            try { StructureScene = new(structure, measurements, result, mode.Number); StructureNotice = $"{mode.Label} · 阻尼 {mode.DampingPercent:G5}% · 正 {result.Input.ResponseAxis} 方向的相对实振型。仅显示已连接且参与拟合的测点。"; }
            catch (ArgumentException error) { StructureNotice = error.Message; }
        }
        foreach (var name in new[] { nameof(Structure), nameof(StructureScene), nameof(StructureStart), nameof(StructureEnd), nameof(SelectedStructureEdge), nameof(StructureSummary) }) Changed(name);
        RebuildStructurePlot(); RefreshStructureCommands();
    }
    private void RebuildStructurePlot()
    {
        if (!structureInitialized) return;
        deformedLines.Clear(); deformedNodes = null; StructurePlot = null;
        var nodes = structure.Nodes(measurements);
        if (nodes.Count > 0)
        {
            var span = StructureModeScene.SpanOf(nodes); var positions = nodes.Select(n => StructureModeScene.Project(n.Position, structureView.Kind)).ToArray();
            var plot = new PlotModel { Title = "结构与相对振型", TitleFontSize = 14, DefaultFont = "Microsoft YaHei UI", DefaultFontSize = 11,
                Background = OxyColors.White, PlotType = PlotType.Cartesian, TextColor = OxyColor.Parse("#526278"),
                TitleColor = OxyColor.Parse("#172B42"), PlotAreaBorderColor = OxyColor.Parse("#DCE3EC") };
            plot.Legends.Add(new Legend { LegendPosition = LegendPosition.TopRight });
            var axisNames = structureView.Kind switch { StructureProjection.XY => ("X (m)", "Y (m)"), StructureProjection.XZ => ("X (m)", "Z (m)"), StructureProjection.YZ => ("Y (m)", "Z (m)"), _ => ("投影水平 (m)", "投影竖直 (m)") };
            // Fixed envelope for every phase; the animation never rescales itself as nodes move.
            var padding = span * (.15 + structureAmplitude / 100);
            plot.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Title = axisNames.Item1, Minimum = positions.Min(p => p.X) - padding, Maximum = positions.Max(p => p.X) + padding, StringFormat = "G4" });
            plot.Axes.Add(new LinearAxis { Position = AxisPosition.Left, Title = axisNames.Item2, Minimum = positions.Min(p => p.Y) - padding, Maximum = positions.Max(p => p.Y) + padding, StringFormat = "G4" });
            var index = nodes.Select((n, i) => (n.MeasurementId, Index: i)).ToDictionary(n => n.MeasurementId, n => n.Index);
            foreach (var edge in structure.Edges)
            {
                var a = index[edge.Start]; var b = index[edge.End];
                var original = new LineSeries { Title = plot.Series.Count == 0 ? "原形" : null, Color = OxyColors.Gray, LineStyle = LineStyle.Dash, MarkerType = MarkerType.Circle, MarkerSize = 3 };
                original.Points.Add(new(positions[a].X, positions[a].Y)); original.Points.Add(new(positions[b].X, positions[b].Y)); plot.Series.Add(original);
                if (StructureScene is not null)
                {
                    var line = new LineSeries { Title = deformedLines.Count == 0 ? "显示变形" : null, Color = OxyColor.Parse("#2458A6"), StrokeThickness = 2.5 };
                    plot.Series.Add(line); deformedLines.Add((line, a, b));
                }
            }
            foreach (var (node, i) in nodes.Select((n, i) => (n, i)))
                plot.Annotations.Add(new TextAnnotation { Text = node.Label, TextPosition = new(positions[i].X, positions[i].Y), TextVerticalAlignment = VerticalAlignment.Top, Stroke = OxyColors.Transparent, TextColor = OxyColors.DimGray });
            if (StructureScene is not null) { deformedNodes = new ScatterSeries { MarkerType = MarkerType.Circle, MarkerFill = OxyColor.Parse("#2458A6"), MarkerSize = 4 }; plot.Series.Add(deformedNodes); }
            StructurePlot = plot; UpdateStructureFrame();
        }
        Changed(nameof(StructurePlot)); Changed(nameof(StructureNotice)); Changed(nameof(StructureDisplayNote));
        RefreshStructureCommands();
    }
    private void SetStructurePhase(double value)
    { if (Set(ref structurePhase, value, nameof(StructurePhase))) UpdateStructureFrame(); }
    private void UpdateStructureFrame()
    {
        if (StructureScene is not { } scene || StructurePlot is null) return;
        var positions = scene.Frame(structurePhase, structureAmplitude / 100).Select(p => StructureModeScene.Project(p, structureView.Kind)).ToArray();
        foreach (var (line, a, b) in deformedLines) { line.Points.Clear(); line.Points.Add(new(positions[a].X, positions[a].Y)); line.Points.Add(new(positions[b].X, positions[b].Y)); }
        deformedNodes!.Points.Clear(); foreach (var p in positions) deformedNodes.Points.Add(new(p.X, p.Y));
        StructurePlot.InvalidatePlot(true);
    }
    public void SetStructureViewActive(bool active)
    { structureViewActive = active; if (!active) PauseStructureAnimation(); RefreshStructureCommands(); }
    public void StartStructureAnimation()
    {
        if (!CanAnimateStructure || structurePlaying) return;
        structureTimer ??= CreateStructureTimer(); structurePlaying = true; structureClock.Restart(); lastStructureTick = TimeSpan.Zero;
        structureTimer.Start(); RefreshStructureCommands();
    }
    private DispatcherTimer CreateStructureTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
        timer.Tick += (_, _) => { var now = structureClock.Elapsed; AdvanceStructureAnimation(now - lastStructureTick); lastStructureTick = now; };
        return timer;
    }
    public void AdvanceStructureAnimation(TimeSpan elapsed)
    {
        if (!structurePlaying) return;
        if (!CanAnimateStructure) { PauseStructureAnimation(); return; }
        if (elapsed < TimeSpan.Zero) throw new ArgumentException("动画时间间隔不能为负。");
        SetStructurePhase((structurePhase + elapsed.TotalSeconds * structureSpeed * 360) % 360);
    }
    public void PauseStructureAnimation()
    {
        structureTimer?.Stop(); structureClock.Stop(); structurePlaying = false;
        if (structureInitialized) { Changed(nameof(StructurePlaying)); Changed(nameof(StructurePlaybackLabel)); PlayStructureCommand.Refresh(); }
    }
    private void RefreshStructureCommands()
    {
        if (!structureInitialized) return;
        if (!CanAnimateStructure && structurePlaying) PauseStructureAnimation();
        foreach (var name in new[] { nameof(CanAnimateStructure), nameof(StructurePlaying), nameof(StructurePlaybackLabel), nameof(StructureDisplayNote) }) Changed(name);
        AddStructureEdgeCommand.Refresh(); RemoveStructureEdgeCommand.Refresh(); ClearStructureCommand.Refresh(); PlayStructureCommand.Refresh(); ResetStructurePhaseCommand.Refresh(); ResetStructureViewCommand.Refresh();
    }
}
