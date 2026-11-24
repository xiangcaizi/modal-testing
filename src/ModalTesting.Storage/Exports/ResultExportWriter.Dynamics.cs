using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace ModalTesting.Storage.Exports;

public sealed partial class ResultExportWriter
{
    private static async Task WriteDynamicsArchive(Stream output, DynamicsModelExport model, CancellationToken token)
    {
        using var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        await TextEntry("model.json", JsonSerializer.Serialize(model.Metadata, new JsonSerializerOptions { WriteIndented = true }));
        await CsvEntry("parameters.csv", model.RealFit is null ? ResultExport.DynamicsParameterHeaders : ResultExport.RealModalParameterHeaders, ResultExport.DynamicsParameterRows(model));
        await CsvEntry("frf.csv", ResultExport.DynamicsCurveHeaders, ResultExport.DynamicsCurveRows(model));
        var parameterHeaders = model.RealFit is null ? ResultExport.DynamicsParameterHeaders : ResultExport.RealModalParameterHeaders;
        await CsvEntry("模态参数.csv", DynamicsTableText.Headers(parameterHeaders, model), DynamicsTableText.Rows(parameterHeaders, ResultExport.DynamicsParameterRows(model)));
        await CsvEntry("频响曲线.csv", DynamicsTableText.Headers(ResultExport.DynamicsCurveHeaders, model), DynamicsTableText.Rows(ResultExport.DynamicsCurveHeaders, ResultExport.DynamicsCurveRows(model)));
        foreach (var name in new[] { "README.txt", "reconstruct.py", "reconstruct_model.m" })
        {
            token.ThrowIfCancellationRequested();
            using var source = typeof(ResultExportWriter).Assembly.GetManifestResourceStream("ModalTesting.Dynamics." + name)
                ?? throw new InvalidOperationException("缺少模型包模板：" + name);
            using var reader = new StreamReader(source, Encoding.UTF8);
            await TextEntry(name, await reader.ReadToEndAsync(token));
        }
        async Task TextEntry(string name, string text)
        {
            token.ThrowIfCancellationRequested();
            await using var stream = archive.CreateEntry(name).Open();
            await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            await writer.WriteAsync(text.AsMemory(), token);
        }
        async Task CsvEntry(string name, IReadOnlyList<string> headers, IEnumerable<object?[]> rows)
        {
            await using var stream = archive.CreateEntry(name).Open();
            await using var writer = new StreamWriter(stream, new UTF8Encoding(true));
            await writer.WriteLineAsync(string.Join(",", headers).AsMemory(), token);
            foreach (var row in rows)
            {
                token.ThrowIfCancellationRequested();
                await writer.WriteLineAsync(string.Join(",", row.Select(Cell)).AsMemory(), token);
            }
        }
    }
}
