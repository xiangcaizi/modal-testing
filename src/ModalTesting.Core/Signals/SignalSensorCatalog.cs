namespace ModalTesting.Core.Signals;

/// <summary>Current project sensor components, including components not bound to an input.</summary>
public sealed class SignalSensorCatalog
{
    public const int MaximumComponents = 512;
    public static SignalSensorCatalog Empty { get; } = new([]);
    public SignalSensorCatalog(IReadOnlyList<SignalSensorSnapshot> components)
    {
        if (components is null || components.Count > MaximumComponents || components.Any(c => c is null))
            throw new ArgumentException("工程传感器档案最多包含 512 个分量。");
        foreach (var item in components) item.Validate();
        if (components.Select(c => c.ComponentId).Distinct().Count() != components.Count)
            throw new ArgumentException("传感器分量身份重复。");
        foreach (var sensor in components.GroupBy(c => c.SensorId))
        {
            if (sensor.Select(c => (c.Name, c.Model, c.SerialNumber)).Distinct().Count() != 1)
                throw new ArgumentException("同一传感器的名称、型号和序列号必须一致。");
            // Older configurations allowed repeated axis labels. Identity comes from ComponentId;
            // the editor prevents new ambiguous labels without making historical projects unreadable.
        }
        Components = Array.AsReadOnly(components.ToArray());
    }
    public IReadOnlyList<SignalSensorSnapshot> Components { get; }
    public void ValidateBindings(SignalSetup? setup)
    {
        if (setup is null) return;
        foreach (var sensor in setup.Channels.Where(c => c.Sensor is not null).Select(c => c.Sensor!))
            if (!Components.Contains(sensor)) throw new ArgumentException("通道传感器与工程档案不一致。");
    }
    public SignalSensorCatalog Merge(IEnumerable<SignalSensorSnapshot> updates)
    {
        var incoming = updates.ToArray();
        _ = new SignalSensorCatalog(incoming);
        var values = Components.Select(c => incoming.FirstOrDefault(u => u.ComponentId == c.ComponentId) ?? c)
            .Concat(incoming.Where(u => Components.All(c => c.ComponentId != u.ComponentId))).ToArray();
        // Name/model/serial describe one physical sensor; calibration remains specific to each component.
        values = values.Select(c => incoming.FirstOrDefault(u => u.SensorId == c.SensorId) is { } identity
            ? c with { Name = identity.Name, Model = identity.Model, SerialNumber = identity.SerialNumber } : c).ToArray();
        return new(values);
    }
    public static SignalSensorCatalog FromSetup(SignalSetup? setup) => new(setup?.Channels.Where(c => c.Sensor is not null).Select(c => c.Sensor!).ToArray() ?? []);
}
