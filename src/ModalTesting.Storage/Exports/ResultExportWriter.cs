using System.Globalization;
using System.Text;

namespace ModalTesting.Storage.Exports;

public sealed partial class ResultExportWriter
{
    public const long MaximumBytes = 64 * 1024 * 1024;
    public Task WriteFileAsync(string path, ResultExport export, bool overwrite = false, CancellationToken token = default) => Task.Run(async () =>
    {
        ArgumentNullException.ThrowIfNull(export); token.ThrowIfCancellationRequested();
        var target = Path.GetFullPath(path);
        if (!string.Equals(Path.GetExtension(target), export.Extension, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException($"此导出需要 {export.Extension} 扩展名。");
        if (!overwrite && File.Exists(target)) throw new IOException("目标文件已存在，请另选文件名或明确允许覆盖。");
        var temporary = Path.Combine(Path.GetDirectoryName(target)!, $".{Path.GetFileName(target)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous))
            {
                if (export.Request.Format == ExportFormat.Zip)
                {
                    if (export.MatrixDynamics is { } matrix) await WriteMatrixDynamicsArchive(stream, matrix, token);
                    else await WriteDynamicsArchive(stream, export.Dynamics ?? throw new ArgumentException("模型包缺少动力学结果。"), token);
                }
                else await using (var writer = new StreamWriter(stream, new UTF8Encoding(export.Request.Format == ExportFormat.Csv, true), 65536, leaveOpen: true) { NewLine = "\r\n" })
                {
                    var row = 0;
                    if (export.Request.Format == ExportFormat.Frf)
                    {
                        var symbol = export.Unit.Symbol.Replace("μ", "u").Replace("²", "^2");
                        foreach (var sample in export.FrfSamples!)
                        {
                            token.ThrowIfCancellationRequested();
                            var line = $"{ResultExport.Number(sample.FrequencyHz)} {ResultExport.Number(sample.Value.Real)} {ResultExport.Number(sample.Value.Imaginary)}";
                            if (row == 0) line += $" Freq Hz Real {symbol} Imag {symbol}";
                            await writer.WriteLineAsync(line.AsMemory(), token); row++;
                        }
                    }
                    else
                    {
                        var headers = export.MatrixDynamics is null ? export.Headers : export.Headers.Select(Cell);
                        await writer.WriteLineAsync(string.Join(",", headers).AsMemory(), token);
                        foreach (var values in export.Rows())
                        {
                            token.ThrowIfCancellationRequested();
                            await writer.WriteLineAsync(string.Join(",", values.Select(Cell)).AsMemory(), token);
                            if (++row % 128 == 0)
                            {
                                await writer.FlushAsync(token);
                                if (stream.Position > MaximumBytes) throw new ArgumentException("导出超过当前 64 MiB 上限，请缩小频段。");
                            }
                        }
                    }
                    await writer.FlushAsync(token);
                }
                if (stream.Position > MaximumBytes) throw new ArgumentException("导出超过当前 64 MiB 上限。");
                stream.Flush(flushToDisk: true);
            }
            token.ThrowIfCancellationRequested();
            if (overwrite && File.Exists(target)) File.Replace(temporary, target, null);
            else File.Move(temporary, target);
            // Cancellation after commit must never be reported as leaving the old file unchanged.
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }, token);

    private static string Cell(object? value)
    {
        if (value is null) return "";
        if (value is double number) return ResultExport.Number(number);
        if (value is int integer) return integer.ToString(CultureInfo.InvariantCulture);
        if (value is long count) return count.ToString(CultureInfo.InvariantCulture);
        if (value is bool boolean) return boolean ? "true" : "false";
        var text = (string)value;
        // Numeric cells stay numeric; external text must not become a spreadsheet formula.
        var first = text.SkipWhile(c => char.IsWhiteSpace(c) || char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format).FirstOrDefault();
        if ("=+-@＝＋－＠".Contains(first) || text.Length > 0 && char.IsControl(text[0])) text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
