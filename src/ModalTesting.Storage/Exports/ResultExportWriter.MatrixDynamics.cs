using System.IO.Compression;
using System.Text;
using System.Text.Json;
using ModalTesting.Core.Models;

namespace ModalTesting.Storage.Exports;
public sealed partial class ResultExportWriter
{
    private static async Task WriteMatrixDynamicsArchive(Stream output,MatrixRealModalFit model,CancellationToken token)
    {
        using var archive=new ZipArchive(output,ZipArchiveMode.Create,leaveOpen:true);
        await Text("model.json",JsonSerializer.Serialize(ResultExport.MatrixMetadata(model),new JsonSerializerOptions { WriteIndented=true }));
        foreach(var chinese in new[]{false,true})
        {
            await Csv(chinese?"模态参数.csv":"parameters.csv",ResultExport.MatrixParameterHeaders(model,chinese),ResultExport.MatrixParameterRows(model,chinese));
            await Csv(chinese?"频响矩阵.csv":"frf.csv",ResultExport.MatrixCurveHeaders(chinese),ResultExport.MatrixCurveRows(model));
        }
        foreach(var name in new[]{"README.txt","reconstruct_matrix.py","reconstruct_matrix_model.m"})
        {
            using var source=typeof(ResultExportWriter).Assembly.GetManifestResourceStream("ModalTesting.MatrixDynamics."+name)??throw new InvalidOperationException("缺少矩阵模型模板。");
            using var reader=new StreamReader(source,Encoding.UTF8);await Text(name,await reader.ReadToEndAsync(token));
        }
        async Task Text(string name,string contents)
        {
            token.ThrowIfCancellationRequested();await using var stream=archive.CreateEntry(name).Open();
            await using var writer=new StreamWriter(stream,new UTF8Encoding(false));await writer.WriteAsync(contents.AsMemory(),token);
        }
        async Task Csv(string name,string[] headers,IEnumerable<object?[]> rows)
        {
            await using var stream=archive.CreateEntry(name).Open();await using var writer=new StreamWriter(stream,new UTF8Encoding(true));
            await writer.WriteLineAsync(string.Join(",",headers.Select(Cell)).AsMemory(),token);
            foreach(var row in rows) { token.ThrowIfCancellationRequested();await writer.WriteLineAsync(string.Join(",",row.Select(Cell)).AsMemory(),token); }
        }
    }
}
