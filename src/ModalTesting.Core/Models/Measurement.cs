namespace ModalTesting.Core.Models;

public enum MeasurementDirection { Unknown, PositiveX, NegativeX, PositiveY, NegativeY, PositiveZ, NegativeZ }

/// <summary>Coordinates use metres in the project's common Cartesian frame; null means unrecorded.</summary>
public sealed record MeasurementPoint(string Code, MeasurementDirection Direction = MeasurementDirection.Unknown,
    double? XMetres = null, double? YMetres = null, double? ZMetres = null)
{
    internal void Validate()
    {
        if (Code is null || Code.Length > 80 || Code != Code.Trim() || Code.Any(char.IsControl) || !Enum.IsDefined(Direction))
            throw new ArgumentException("测点编号应为不超过 80 字的单行文字，方向必须有效。");
        var xyz = new[] { XMetres, YMetres, ZMetres };
        if (xyz.Any(v => v is not null) && xyz.Any(v => v is null || !double.IsFinite(v.Value)))
            throw new ArgumentException("坐标须全部留空，或填写三个有限数值（m）。");
    }
}

public sealed class MeasurementDefinition
{
    public MeasurementDefinition(Guid id, string name, MeasurementPoint response, MeasurementPoint excitation)
    {
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(name) || name.Length > 80 || name != name.Trim() || name.Any(char.IsControl))
            throw new ArgumentException("测量项需要有效 ID 和不超过 80 字的唯一名称。");
        ArgumentNullException.ThrowIfNull(response); ArgumentNullException.ThrowIfNull(excitation);
        response.Validate(); excitation.Validate();
        Id = id; Name = name; Response = response; Excitation = excitation;
    }
    public Guid Id { get; }
    public string Name { get; }
    public MeasurementPoint Response { get; }
    public MeasurementPoint Excitation { get; }
    public static MeasurementDefinition Unspecified(string name = "测量 1") => new(Guid.NewGuid(), name, new(""), new(""));
}

public sealed class Measurement
{
    public Measurement(MeasurementDefinition definition, MeasurementData data)
    {
        ArgumentNullException.ThrowIfNull(definition); ArgumentNullException.ThrowIfNull(data);
        Definition = definition; Data = data;
    }
    public MeasurementDefinition Definition { get; }
    public MeasurementData Data { get; }
}
