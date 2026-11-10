using System.IO;
using ModalTesting.Desktop.Reporting;
using ModalTesting.Storage.Exports;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    public async Task<PreparedReport?> PrepareReportAsync(CancellationToken token = default)
    {
        if (!CanGenerateReport) return null;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        exportCancellation = cancellation; IsBusy = true; ErrorMessage = ""; StatusText = "正在生成报告预览，可使用全局取消…";
        try
        {
            cancellation.Token.ThrowIfCancellationRequested();
            var project = CaptureProject(); var source = exportSource!.Kind; var name = ProjectName; var state = ProjectState;
            var version = typeof(MainWindowViewModel).Assembly.GetName().Version!.ToString(3);
            var snapshot = await Task.Run(() => AnalysisReport.Prepare(project, source, name, state, version, token: cancellation.Token), cancellation.Token);
            var result = await ReportRenderer.BuildAsync(snapshot, cancellation.Token);
            StatusText = $"报告预览已生成：{result.Pages.Count} 页，{result.Figures.Count} 张图。工程保存状态不变。"; return result;
        }
        catch (OperationCanceledException) { StatusText = "已取消生成报告。"; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
        { ErrorMessage = "无法生成报告：" + error.Message; StatusText = "报告未生成，当前工程保留。"; }
        finally { exportCancellation = null; IsBusy = false; }
        return null;
    }
}
