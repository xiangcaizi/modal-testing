using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

namespace ModalTesting.Desktop;

public partial class MainWindow : Window
{
    public static RoutedUICommand ImportCmpCommand { get; } = new("导入 CMP", nameof(ImportCmpCommand), typeof(MainWindow),
        new InputGestureCollection { new KeyGesture(Key.O, ModifierKeys.Control | ModifierKeys.Shift) });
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

    private void CancelImport_Click(object sender, RoutedEventArgs e)
    {
        importCancellation?.Cancel();
        viewModel.CancelFit();
        viewModel.CancelProjectOperation();
        viewModel.CancelAcquisition();
        viewModel.CancelSpectra();
        viewModel.CancelVoltage();
    }

    private async void ImportCmp_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        if (!viewModel.CanImport) return;
        var dialog = new OpenFileDialog
        {
            Title = "导入 CMP 模态参数文件", Filter = "CMP 模态参数 (*.cmp)|*.cmp",
            CheckFileExists = true, Multiselect = false
        };
        var samples = Path.Combine(Environment.CurrentDirectory, "data", "fixtures", "reference");
        if (Directory.Exists(samples)) dialog.InitialDirectory = samples;
        if (dialog.ShowDialog(this) != true) return;
        using var cancellation = new CancellationTokenSource();
        importCancellation = cancellation;
        try
        {
            await viewModel.ImportCmpAsync(dialog.FileName, import =>
            {
                var unitDialog = new CmpUnitSelectionWindow(Path.GetFileName(import.Source)) { Owner = this };
                return unitDialog.ShowDialog() == true ? unitDialog.SelectedUnit : null;
            }, cancellation.Token);
        }
        finally { importCancellation = null; }
    }

    protected override void OnClosed(EventArgs e)
    {
        importCancellation?.Cancel();
        viewModel.CancelFit();
        viewModel.CancelProjectOperation();
        viewModel.CancelAcquisition();
        viewModel.CancelSpectra();
        base.OnClosed(e);
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void About_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            this,
            "模态测试 0.8.0\n\n支持模拟敲击、复核、谱平均、H1 频响与相干、工程保存与回放。\n保留 FRF 曲线、CMP 参考参数及局部孤立模态拟合。\n新增 USB-4431 原始电压采集，实机验收待完成。\n传感器标定接入和多模态拟合尚未实现。",
            "关于模态测试",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }
}
