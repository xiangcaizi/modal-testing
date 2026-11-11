using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ModalTesting.Core.Models;

public sealed record MatrixDof(string Code, string Axis) { public string Label => $"{Code} +{Axis}"; }
public sealed record MatrixCell(int Row, int Column, IReadOnlyList<Measurement> Items)
{
    public string Label => Items.Count == 0 ? "缺失" : Items.Count > 1 ? $"重复 {Items.Count} 项" : Items[0].Definition.Name;
}

/// <summary>Metadata-only inspection; missing cells are never filled with zeros.</summary>
public sealed class FrfMatrixLayout
{
    public FrfMatrixLayout(IEnumerable<Measurement> measurements)
    {
        var items = measurements.Take(129).ToArray(); var issues = new List<string>();
        if (items.Length is < 1 or > 128 || items.Select(m => m.Definition.Id).Distinct().Count() != items.Length)
            issues.Add("请选择 1—128 条不同的频响项。");
        MatrixDof Dof(MeasurementPoint p) => new(p.Code.ToUpperInvariant(), SharedModalInput.Axis(p.Direction));
        Rows = Array.AsReadOnly(items.Select(m => Dof(m.Definition.Response)).Distinct().OrderBy(d => d.Code, StringComparer.Ordinal).ThenBy(d => d.Axis).ToArray());
        Columns = Array.AsReadOnly(items.Select(m => Dof(m.Definition.Excitation)).Distinct().OrderBy(d => d.Code, StringComparer.Ordinal).ThenBy(d => d.Axis).ToArray());
        if (Rows.Count > 32 || Columns.Count > 16 || Rows.Count * Columns.Count > 128) issues.Add("矩阵上限为 32 个响应、16 个参考和 128 个组合。");
        foreach (var m in items)
        {
            if (m.Data.Frf is null) issues.Add(m.Definition.Name + "：缺少已加入工程的频响。");
            else if (m.Data.Frf.SourceUnit.Quantity != ModalTesting.Core.Units.FrfQuantity.DisplacementPerForce) issues.Add(m.Definition.Name + "：矩阵需要位移/力频响。");
            if (new[] { m.Definition.Response, m.Definition.Excitation }.Any(p => p.Code.Length == 0 || p.Direction == MeasurementDirection.Unknown))
                issues.Add(m.Definition.Name + "：请补齐激励/响应点及方向。");
        }
        foreach (var group in items.SelectMany(m => new[] { m.Definition.Response, m.Definition.Excitation }).GroupBy(p => p.Code, StringComparer.OrdinalIgnoreCase))
            if (group.Select(p => (p.XMetres,p.YMetres,p.ZMetres)).Distinct().Count() > 1) issues.Add(group.Key + "：同一测点坐标不一致。");
        var cells = new List<MatrixCell>();
        if (Rows.Count * Columns.Count <= 128)
            for (var r = 0; r < Rows.Count; r++) for (var c = 0; c < Columns.Count; c++)
            {
                var matches = items.Where(m => Dof(m.Definition.Response) == Rows[r] && Dof(m.Definition.Excitation) == Columns[c]).ToArray();
                cells.Add(new(r,c,Array.AsReadOnly(matches)));
                if (matches.Length != 1) issues.Add($"{Columns[c].Label} → {Rows[r].Label}：{(matches.Length == 0 ? "缺失" : "重复，请只选择一次测量")}");
            }
        Cells = cells.AsReadOnly(); Issues = issues.AsReadOnly();
    }
    public IReadOnlyList<MatrixDof> Rows { get; }
    public IReadOnlyList<MatrixDof> Columns { get; }
    public IReadOnlyList<MatrixCell> Cells { get; }
    public IReadOnlyList<string> Issues { get; }
}

public sealed class FrfMatrixInput
{
    public FrfMatrixInput(IEnumerable<Measurement> measurements, double minimumHz, double maximumHz, bool conditionsConfirmed)
    {
        if (!conditionsConfirmed) throw new ArgumentException("请确认结构状态、标定、相位和方向约定一致；每条频响对应单独激励或已正确分离的输入。");
        if (!double.IsFinite(minimumHz) || !double.IsFinite(maximumHz) || minimumHz <= 0 || maximumHz <= minimumHz) throw new ArgumentException("矩阵频段须为有效的正频率范围。");
        Layout = new(measurements); if (Layout.Issues.Count > 0) throw new ArgumentException(string.Join("\n",Layout.Issues));
        var items = Layout.Cells.Select(c => c.Items.Single()).ToArray();
        var bands = items.Select(m => m.Data.Frf!.Samples.Where(p => p.FrequencyHz >= minimumHz && p.FrequencyHz <= maximumHz).ToArray()).ToArray();
        if (bands[0].Length is < 3 or > 20000 || (long)bands[0].Length * items.Length > 200000) throw new ArgumentException("矩阵需要 3—20000 个频率行，合计最多 20 万个复数频点。");
        if (items.Any(m => minimumHz < m.Data.Frf!.MinimumFrequencyHz || maximumHz > m.Data.Frf!.MaximumFrequencyHz) ||
            bands.Any(b => !b.Select(p => p.FrequencyHz).SequenceEqual(bands[0].Select(p => p.FrequencyHz))))
            throw new ArgumentException("频段须在每条输入范围内，且频率行完全相同；不插值或补零。");
        MinimumHz = minimumHz; MaximumHz = maximumHz; Measurements = Array.AsReadOnly(items);
        Frequencies = Array.AsReadOnly(bands[0].Select(p => p.FrequencyHz).ToArray());
        Values = Array.AsReadOnly(bands.Select((b,i) => (IReadOnlyList<Complex>)Array.AsReadOnly(b.Select(p => p.Value *
            (SharedModalInput.Sign(items[i].Definition.Response.Direction) * SharedModalInput.Sign(items[i].Definition.Excitation.Direction))).ToArray())).ToArray());
        using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream,Encoding.UTF8,true);
        writer.Write(CmifResult.Algorithm); writer.Write(minimumHz); writer.Write(maximumHz);
        foreach (var m in items)
        {
            writer.Write(JsonSerializer.Serialize(m.Definition)); writer.Write(m.Data.Frf!.Source); writer.Write(m.Data.Frf.SourceUnit.Symbol); writer.Write((int)m.Data.Frf.UnitOrigin);
            foreach (var p in m.Data.Frf.Samples) { writer.Write(p.FrequencyHz); writer.Write(p.Value.Real); writer.Write(p.Value.Imaginary); }
        }
        writer.Flush(); Fingerprint = Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }
    public FrfMatrixLayout Layout { get; }
    public IReadOnlyList<Measurement> Measurements { get; }
    public IReadOnlyList<double> Frequencies { get; }
    /// <summary>Row-major cells, each containing positive-axis SI receptance samples.</summary>
    public IReadOnlyList<IReadOnlyList<Complex>> Values { get; }
    public double MinimumHz { get; }
    public double MaximumHz { get; }
    public string Fingerprint { get; }
    public bool Matches(IEnumerable<Measurement> current)
    {
        var map = current.ToDictionary(m => m.Definition.Id);
        return Measurements.All(m => map.TryGetValue(m.Definition.Id,out var c) && c.Definition.Name == m.Definition.Name && c.Definition.Response == m.Definition.Response &&
            c.Definition.Excitation == m.Definition.Excitation && ReferenceEquals(c.Data.Frf,m.Data.Frf));
    }
}

public sealed class CmifResult
{
    public const string Algorithm = "frf-matrix-cmif-svd-si-v1";
    public CmifResult(FrfMatrixInput input, IEnumerable<IEnumerable<double>> singularValues)
    {
        Input = input; var rows = singularValues.Select(v => v.ToArray()).ToArray();
        var count = Math.Min(input.Layout.Rows.Count,input.Layout.Columns.Count);
        if (rows.Length != input.Frequencies.Count || rows.Any(v => v.Length != count || v.Any(s => !double.IsFinite(s) || s < 0 || !double.IsFinite(s*s)) ||
            v.Zip(v.Skip(1),(a,b) => a < b).Any(x => x))) throw new ArgumentException("CMIF 奇异值应完整、有限、非负且按大小降序。");
        SingularValues = Array.AsReadOnly(rows.Select(v => (IReadOnlyList<double>)Array.AsReadOnly(v)).ToArray());
    }
    public FrfMatrixInput Input { get; }
    public IReadOnlyList<IReadOnlyList<double>> SingularValues { get; }
}
