using System.Windows.Input;
using Microsoft.Win32;

namespace ModalTesting.Desktop;

public partial class MainWindow
{
    public static RoutedUICommand ExportResultsCommand { get; } = new("导出结果", nameof(ExportResultsCommand), typeof(MainWindow));
    public static RoutedUICommand PreviewReportCommand { get; } = new("分析报告预览", nameof(PreviewReportCommand), typeof(MainWindow));
    private async void Report_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        if (!viewModel.CanGenerateReport || projectDialogOpen) return;
        projectDialogOpen = true;
        try
        {
            var report = await viewModel.PrepareReportAsync();
            if (report is not null && IsLoaded) new Views.ReportPreviewWindow(report) { Owner = this }.ShowDialog();
        }
        finally { projectDialogOpen = false; CommandManager.InvalidateRequerySuggested(); }
    }
    private void ShowExport_Click(object sender, System.Windows.RoutedEventArgs e) => viewModel.SelectedTab = 6;
    private void Export_CanExecute(object sender, CanExecuteRoutedEventArgs e) => e.CanExecute = (e.Command == PreviewReportCommand ? viewModel.CanGenerateReport : viewModel.CanExport) && !projectDialogOpen;
    private async void Export_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        if (!viewModel.CanExport || projectDialogOpen) return;
        viewModel.SelectedTab = 6;
        if (!viewModel.ValidateExportSelection()) return;
        projectDialogOpen = true;
        try
        {
            var ext = viewModel.ExportExtension;
            var dialog = new SaveFileDialog { Title = "导出所选结果", Filter = ext == ".zip" ? "动力学模型包 (*.zip)|*.zip" : ext == ".frf" ? "FRF 曲线 (*.frf)|*.frf" : "CSV 表格 (*.csv)|*.csv",
                DefaultExt = ext, AddExtension = true, OverwritePrompt = true, FileName = viewModel.SuggestedExportName };
            if (dialog.ShowDialog(this) == true) await viewModel.ExportResultsAsync(dialog.FileName, overwrite: true);
        }
        finally { projectDialogOpen = false; CommandManager.InvalidateRequerySuggested(); }
    }
}
