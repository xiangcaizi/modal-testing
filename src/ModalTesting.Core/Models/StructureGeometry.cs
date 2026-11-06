namespace ModalTesting.Core.Models;

public sealed record StructureEdge(Guid Start, Guid End);
public readonly record struct Position3(double X, double Y, double Z);
public readonly record struct Position2(double X, double Y);
public sealed record StructureNode(Guid MeasurementId, string Label, Position3 Position);
public enum StructureProjection { Isometric, XY, XZ, YZ }

/// <summary>Explicit, undirected connections between measured response points; never inferred from point order.</summary>
public sealed class StructureGeometry
{
    public const string Format = "measured-edges-v1";
    public const int MaximumEdges = 512;
    public static StructureGeometry Empty { get; } = new([]);
    public StructureGeometry(IEnumerable<StructureEdge> edges)
    {
        ArgumentNullException.ThrowIfNull(edges);
        var items = edges.Take(MaximumEdges + 1).ToArray();
        if (items.Length > MaximumEdges || items.Any(e => e is null || e.Start == Guid.Empty || e.End == Guid.Empty || e.Start == e.End))
            throw new ArgumentException("结构最多支持 512 条连线，端点必须是两个不同的测量项。");
        var pairs = items.Select(e => e.Start.CompareTo(e.End) < 0 ? (e.Start, e.End) : (e.End, e.Start));
        if (pairs.Distinct().Count() != items.Length) throw new ArgumentException("结构中存在重复连线（正反方向视为同一条）。");
        Edges = Array.AsReadOnly(items);
    }
    public IReadOnlyList<StructureEdge> Edges { get; }
    public IReadOnlyList<StructureNode> Nodes(IEnumerable<Measurement> measurements)
    {
        var ids = Edges.SelectMany(e => new[] { e.Start, e.End }).ToHashSet();
        var items = measurements.Where(m => ids.Contains(m.Definition.Id)).ToArray();
        if (items.Length != ids.Count) throw new ArgumentException("结构连线引用了不存在的测量项。");
        var nodes = items.Select(m =>
        {
            var p = m.Definition.Response;
            if (string.IsNullOrEmpty(p.Code) || p.XMetres is null || p.YMetres is null || p.ZMetres is null)
                throw new ArgumentException($"{m.Definition.Name} 缺少响应点编号或完整坐标，请先在测点信息中填写。");
            if (new[] { p.XMetres.Value, p.YMetres.Value, p.ZMetres.Value }.Any(v => !double.IsFinite(v) || Math.Abs(v) > 1e9))
                throw new ArgumentException("结构显示要求坐标有限，且绝对值不超过 10⁹ m。");
            return new StructureNode(m.Definition.Id, p.Code, new(p.XMetres.Value, p.YMetres.Value, p.ZMetres.Value));
        }).ToArray();
        var lookup = nodes.ToDictionary(n => n.MeasurementId);
        foreach (var edge in Edges)
        {
            var a = lookup[edge.Start].Position; var b = lookup[edge.End].Position;
            if (Math.Max(Math.Abs(a.X - b.X), Math.Max(Math.Abs(a.Y - b.Y), Math.Abs(a.Z - b.Z))) < 1e-12)
                throw new ArgumentException("连线端点坐标重合或距离小于 10⁻¹² m，请检查测点坐标。");
        }
        return Array.AsReadOnly(nodes);
    }
}

/// <summary>Display deformation only. Amplitude is a fraction of geometry span, never a predicted displacement.</summary>
public sealed class StructureModeScene
{
    public StructureModeScene(StructureGeometry geometry, IEnumerable<Measurement> measurements, SharedModalResult result, int modeNumber)
    {
        ArgumentNullException.ThrowIfNull(geometry); ArgumentNullException.ThrowIfNull(result);
        var items = measurements.ToArray(); Nodes = geometry.Nodes(items);
        if (Nodes.Count < 2) throw new ArgumentException("请先添加结构连线。");
        if (!result.Input.Matches(items)) throw new ArgumentException("共同模态结果已与测点或输入不一致。");
        if (modeNumber < 1 || modeNumber > result.Modes.Count) throw new ArgumentException("振型阶次无效。");
        var components = result.Input.Channels.Select((c, i) => (c.Definition.Id, Value: result.Shapes[modeNumber - 1].Components[i])).ToDictionary(c => c.Id, c => c.Value);
        if (Nodes.Any(n => !components.ContainsKey(n.MeasurementId))) throw new ArgumentException("部分连线端点未参与当前共同拟合，暂仅显示原形。请调整连线或重新选择测点共同拟合。");
        Components = Array.AsReadOnly(Nodes.Select(n => components[n.MeasurementId]).ToArray());
        Axis = result.Input.ResponseAxis; Geometry = geometry;
        Span = SpanOf(Nodes); ModeNumber = modeNumber;
    }
    public StructureGeometry Geometry { get; }
    public IReadOnlyList<StructureNode> Nodes { get; }
    public IReadOnlyList<double> Components { get; }
    public string Axis { get; }
    public double Span { get; }
    public int ModeNumber { get; }
    public IReadOnlyList<Position3> Frame(double phaseDegrees, double amplitudeFraction)
    {
        if (!double.IsFinite(phaseDegrees) || !double.IsFinite(amplitudeFraction) || amplitudeFraction is < 0 or > .5)
            throw new ArgumentException("显示相位须有限，显示幅度须为结构跨度的 0—50%。");
        var factor = Span * amplitudeFraction * Math.Cos((phaseDegrees % 360) * Math.PI / 180);
        return Array.AsReadOnly(Nodes.Select((n, i) => new Position3(n.Position.X + (Axis == "X" ? factor * Components[i] : 0),
            n.Position.Y + (Axis == "Y" ? factor * Components[i] : 0), n.Position.Z + (Axis == "Z" ? factor * Components[i] : 0))).ToArray());
    }
    public static double SpanOf(IReadOnlyList<StructureNode> nodes) => nodes.Count == 0 ? 1 : Math.Max(nodes.Max(n => n.Position.X) - nodes.Min(n => n.Position.X),
        Math.Max(nodes.Max(n => n.Position.Y) - nodes.Min(n => n.Position.Y), nodes.Max(n => n.Position.Z) - nodes.Min(n => n.Position.Z)));
    public static Position2 Project(Position3 p, StructureProjection projection) => projection switch
    {
        StructureProjection.XY => new(p.X, p.Y), StructureProjection.XZ => new(p.X, p.Z), StructureProjection.YZ => new(p.Y, p.Z),
        StructureProjection.Isometric => new((p.X - p.Y) / Math.Sqrt(2), -(p.X + p.Y) / Math.Sqrt(6) + p.Z * Math.Sqrt(2d / 3)),
        _ => throw new ArgumentException("未知结构视图。")
    };
}
