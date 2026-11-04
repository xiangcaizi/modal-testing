using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

namespace ModalTesting.Desktop;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel viewModel = new();
    private CancellationTokenSource? importCancellation;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.CanImport)) CommandManager.InvalidateRequerySuggested();
        };
    }

    private void Open_CanExecute(object sender, CanExecuteRoutedEventArgs e) => e.CanExecute = viewModel.CanImport;

    private async void Open_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        if (!viewModel.CanImport) return;
        var dialog = new OpenFileDialog
        {
            Title = "导入 FRF 频率响应文件", Filter = "FRF 频率响应 (*.frf)|*.frf",
            CheckFileExists = true, Multiselect = false
        };
        var samples = Path.Combine(Environment.CurrentDirectory, "data", "fixtures", "reference");
        if (Directory.Exists(samples)) dialog.InitialDirectory = samples;
        if (dialog.ShowDialog(this) != true) return;
        using var cancellation = new CancellationTokenSource();
        importCancellation = cancellation;
        try
        {
            await viewModel.ImportAsync(dialog.FileName, import =>
            {
                var unitDialog = new UnitSelectionWindow(Path.GetFileName(import.Source)) { Owner = this };
                return unitDialog.ShowDialog() == true ? unitDialog.SelectedUnit : null;
            }, cancellation.Token);
        }
        finally { importCancellation = null; }
    }

    private void CancelImport_Click(object sender, RoutedEventArgs e) => importCancellation?.Cancel();

    protected override void OnClosed(EventArgs e)
    {
        importCancellation?.Cancel();
        base.OnClosed(e);
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void About_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            this,
            "模态测试 · FRF 数据查看\n\n支持 FRF 导入、单位确认、频响曲线和数据表。\n采集、模态拟合和工程保存尚未实现。",
            "关于模态测试",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }
}
