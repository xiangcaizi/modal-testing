using System.Globalization;
using System.Text;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Storage.Formats;

public sealed class CmpReader
{
    public const int MaximumModes = 10_000;
    public const int MaximumPoints = 10_000;
    public const int MaximumShapeValues = 200_000;
    public const int MaximumLineLength = 256_000;
    public const long MaximumFileBytes = 8 * 1024 * 1024;

    public Task<CmpImport> ReadFileAsync(string path, CancellationToken cancellationToken = default) => Task.Run(() =>
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaximumFileBytes) throw new CmpFormatException(0, "文件超过当前支持的 8 MiB 上限。");
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: true);
        return Read(reader, Path.GetFullPath(path), cancellationToken);
    }, cancellationToken);

    public CmpImport Read(TextReader reader, string source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        var cursor = new Cursor(reader, cancellationToken);
        var modeCount = cursor.Count("MODES", MaximumModes);
        var pointCount = cursor.Count("PNTS", MaximumPoints);
        if ((long)modeCount * pointCount > MaximumShapeValues)
            throw cursor.Error("振型系数总数超过 200000 上限。");
        if (cursor.Take("REALM").Value != "1") throw cursor.Error("当前仅支持 REALM 1（实模态）。");

        var parameters = new (double Frequency, double Damping, double? Mass, double? Stiffness)[modeCount];
        for (var i = 0; i < modeCount; i++)
        {
            var frequency = cursor.Number("WN");
            if (frequency <= 0) throw cursor.Error("WN 固有频率必须大于零，单位为 Hz。");
            var damping = cursor.Number("ZETA");
            if (damping < 0 || damping >= 1) throw cursor.Error("当前支持 0 ≤ ZETA < 1 的阻尼比（不是百分数）。");
            double? mass = null, stiffness = null;
            if (cursor.Peek()?.Key == "MASS")
            {
                mass = cursor.Number("MASS");
                stiffness = cursor.Number("STIFK");
            }
            parameters[i] = (frequency, damping, mass, stiffness);
        }

        var locations = new double[pointCount];
        for (var i = 0; i < pointCount; i++) locations[i] = cursor.Number("LOCNS");
        var modes = new ModalMode[modeCount];
        for (var i = 0; i < modeCount; i++)
        {
            var row = cursor.Take("MODSH");
            var parts = row.Value!.Split(',');
            if (parts.Length != pointCount) throw cursor.Error($"本阶 MODSH 应包含 {pointCount} 个逗号分隔的测点系数。");
            var shape = parts.Select(p => ParseNumber(p.Trim(), row.Line, "MODSH")).ToArray();
            var p = parameters[i];
            modes[i] = new ModalMode(p.Frequency, p.Damping, p.Mass, p.Stiffness, shape);
        }

        CmpUnitSystem? unit = null;
        if (cursor.Peek() is { } footer)
        {
            unit = CmpUnitSystem.Parse(footer.Key);
            if (unit is null || footer.Value is not null)
                throw new CmpFormatException(footer.Line, "末行应为 METRIC 或 IMPERIAL；不支持额外字段或未知单位制。");
            cursor.Consume();
            if (cursor.Peek() is { } extra) throw new CmpFormatException(extra.Line, "单位声明后不能有其他数据。");
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new CmpImport(modes, locations, unit, source);
    }

    private static double ParseNumber(string text, int line, string key)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value))
            throw new CmpFormatException(line, $"{key} 必须为有限数，使用小数点，可使用科学计数法。");
        return value;
    }

    private sealed record Row(string Key, string? Value, int Line);

    private sealed class Cursor(TextReader reader, CancellationToken cancellationToken)
    {
        private Row? pending;
        private bool ended;
        private int lineNumber, lastConsumedLine;
        private long characters;

        public Row? Peek()
        {
            while (pending is null && !ended)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var line = reader.ReadLine();
                if (line is null) { ended = true; break; }
                lineNumber++;
                characters += line.Length + 1L;
                if (line.Length > MaximumLineLength || characters > MaximumFileBytes)
                    throw new CmpFormatException(lineNumber, "内容超过行长或总长度上限。");
                if (lineNumber == 1) line = line.TrimStart('\uFEFF');
                if (string.IsNullOrWhiteSpace(line)) continue;
                var columns = line.Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
                pending = new Row(columns[0], columns.Length == 2 ? columns[1].Trim() : null, lineNumber);
            }
            return pending;
        }

        public Row Consume()
        {
            var row = Peek() ?? throw new CmpFormatException(lineNumber + 1, "文件提前结束。");
            lastConsumedLine = row.Line;
            pending = null;
            return row;
        }

        public Row Take(string key)
        {
            var row = Peek() ?? throw new CmpFormatException(lineNumber + 1, $"文件提前结束，缺少 {key}。");
            if (row.Key != key || string.IsNullOrWhiteSpace(row.Value))
                throw new CmpFormatException(row.Line, $"此处应为 {key} 及其数值，实际为 {row.Key}。");
            return Consume();
        }

        public int Count(string key, int maximum)
        {
            var row = Take(key);
            if (!int.TryParse(row.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count < 1 || count > maximum)
                throw Error($"{key} 必须为 1—{maximum} 之间的整数。");
            return count;
        }

        public double Number(string key)
        {
            var row = Take(key);
            return ParseNumber(row.Value!, row.Line, key);
        }

        public CmpFormatException Error(string message) => new(lastConsumedLine, message);
    }
}
