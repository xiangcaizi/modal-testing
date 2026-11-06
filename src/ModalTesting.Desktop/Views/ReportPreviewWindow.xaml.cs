using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using ModalTesting.Desktop.Reporting;

namespace ModalTesting.Desktop.Views;

public partial class ReportPreviewWindow : Window
{
    private readonly PreparedReport report;
    private readonly CancellationTokenSource cancellation = new();
    private int page;
    private bool writing;
    public ReportPreviewWindow(PreparedReport report)
    {
        InitializeComponent(); this.report = report;
        Summary.Text = $"{report.Snapshot.ProjectName} · {report.Pages.Count} 页 · {report.Figures.Count} 张图 · 报告 {report.Snapshot.Id:D}";
        FigureChoice.ItemsSource = report.Figures; FigureChoice.SelectedIndex = 0; ShowPage();
    }
    private void ShowPage()
    {
        using var stream = new MemoryStream(report.Pages[page]); var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.StreamSource = stream; image.EndInit(); image.Freeze();
        PageImage.Source = image; PageNumber.Text = $"{page + 1} / {report.Pages.Count}"; Previous.IsEnabled = page > 0; Next.IsEnabled = page + 1 < report.Pages.Count;
    }
    private void Previous_Click(object sender, RoutedEventArgs e) { if (page > 0) { page--; ShowPage(); } }
    private void Next_Click(object sender, RoutedEventArgs e) { if (page + 1 < report.Pages.Count) { page++; ShowPage(); } }
    private async void ExportPdf_Click(object sender, RoutedEventArgs e) => await Save(".pdf", "PDF 报告", () => report.Pdf);
    private async void ExportArchive_Click(object sender, RoutedEventArgs e) => await Save(".zip", "PNG 图表与来源清单", () => report.CreateFigureArchive(cancellation.Token));
    private async void ExportPng_Click(object sender, RoutedEventArgs e)
    { if (FigureChoice.SelectedItem is ReportFigure figure) await Save(".png", "PNG 图表", () => figure.Png); }
    private async Task Save(string extension, string title, Func<ReadOnlyMemory<byte>> content)
    {
        if (writing) return;
        var dialog = new SaveFileDialog { Title = title, Filter = $"{title} (*{extension})|*{extension}", DefaultExt = extension, AddExtension = true, OverwritePrompt = true,
            FileName = "modal-report-" + report.Snapshot.Id.ToString("N")[..12] + (extension == ".png" ? $"-{FigureChoice.SelectedIndex + 1:000}" : "") + extension };
        if (dialog.ShowDialog(this) != true) return;
        writing = true; Actions.IsEnabled = false; Status.Text = "正在导出…";
        try
        {
            var data = await Task.Run(content, cancellation.Token);
            await PreparedReport.WriteFileAsync(dialog.FileName, data, extension, true, cancellation.Token);
            Status.Text = "已导出 " + Path.GetFileName(dialog.FileName) + "。工程保存状态不变。";
        }
        catch (OperationCanceledException) { Status.Text = "已取消导出。"; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { Status.Text = "导出未完成：" + error.Message; }
        finally { writing = false; Actions.IsEnabled = true; }
    }
    protected override void OnClosed(EventArgs e) { cancellation.Cancel(); base.OnClosed(e); }
}
