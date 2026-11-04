using System.Globalization;
using System.Numerics;
using System.Text;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Storage.Formats;

public sealed class FrfReader
{
    public const int MaximumPoints = 200_000;
    public const int MaximumLineLength = 4096;
    public const long MaximumFileBytes = 32 * 1024 * 1024;

    public Task<FrfImport> ReadFileAsync(string path, CancellationToken cancellationToken = default) => Task.Run(() =>
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaximumFileBytes)
            throw new FrfFormatException(0, "文件超过当前支持的 32 MiB 上限。");
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: true);
        return Read(reader, Path.GetFullPath(path), cancellationToken);
    }, cancellationToken);

    public FrfImport Read(TextReader reader, string source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        var samples = new List<FrfSample>();
        FrfUnit? unit = null;
        var lineNumber = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = reader.ReadLine();
            if (line is null) break;
            lineNumber++;
            if (line.Length > MaximumLineLength)
                throw new FrfFormatException(lineNumber, "单行超过 4096 字符上限。");
            if (lineNumber == 1) line = line.TrimStart('\uFEFF');
            if (string.IsNullOrWhiteSpace(line)) continue;
            var columns = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var hasHeader = samples.Count == 0 && columns.Length == 9;
            if (columns.Length != 3 && !hasHeader)
                throw new FrfFormatException(lineNumber, "应有频率、实部、虚部三列；仅首个数据行可附加 Freq Hz Real 单位 Imag 单位。");

            if (hasHeader)
            {
                if (columns[3] != "Freq" || columns[5] != "Real" || columns[7] != "Imag")
                    throw new FrfFormatException(lineNumber, "列说明应为 Freq Hz Real 单位 Imag 单位。");
                if (columns[4] != "Hz")
                    throw new FrfFormatException(lineNumber, $"不支持频率单位“{columns[4]}”，当前要求 Hz。");
                unit = FrfUnit.Parse(columns[6])
                    ?? throw new FrfFormatException(lineNumber, $"不支持频响单位“{columns[6]}”。");
                var imaginaryUnit = FrfUnit.Parse(columns[8]);
                if (unit != imaginaryUnit)
                    throw new FrfFormatException(lineNumber, "实部和虚部的单位必须一致且受支持。");
            }

            var frequency = ParseNumber(columns[0], lineNumber, "频率");
            var real = ParseNumber(columns[1], lineNumber, "实部");
            var imaginary = ParseNumber(columns[2], lineNumber, "虚部");
            if (frequency < 0 || (samples.Count > 0 && frequency <= samples[^1].FrequencyHz))
                throw new FrfFormatException(lineNumber, "频率必须非负且严格递增，不能重复或倒序。");
            var sample = new FrfSample(frequency, new Complex(real, imaginary));
            if (!double.IsFinite(sample.Magnitude))
                throw new FrfFormatException(lineNumber, "复数幅值超出数值范围。");
            if (samples.Count == MaximumPoints)
                throw new FrfFormatException(lineNumber, "数据超过当前支持的 200000 点上限。");
            samples.Add(sample);
        }

        if (samples.Count < 2)
            throw new FrfFormatException(lineNumber, "文件至少需要两个有效数据点。");
        return new FrfImport(samples, unit, source);
    }

    private static double ParseNumber(string text, int lineNumber, string column)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value))
            throw new FrfFormatException(lineNumber, $"{column}必须为有限数，使用小数点，可使用科学计数法。");
        return value;
    }
}
