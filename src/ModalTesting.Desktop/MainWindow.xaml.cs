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
    private readonly MainWindowViewModel viewModel;
    private CancellationTokenSource? importCancellation;

    public MainWindow() : this(new MainWindowViewModel()) { }

    public MainWindow(MainWindowViewModel model)
    {
        viewModel = model ?? throw new ArgumentNullException(nameof(model));
        InitializeComponent();
        DataContext = viewModel;
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainWindowViewModel.CanImport) or nameof(MainWindowViewModel.CanExport)) CommandManager.InvalidateRequerySuggested();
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
        viewModel.CancelSpectralFit();
        viewModel.CancelMultiMode();
        viewModel.CancelSharedModal();
        viewModel.CancelVoltage();
        viewModel.CancelExport();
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
        viewModel.CancelSpectralFit();
        viewModel.CancelMultiMode();
        viewModel.CancelSharedModal();
        viewModel.CancelExport();
        viewModel.PauseStructureAnimation();
        base.OnClosed(e);
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void About_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            this,
            "模态测试 0.16.0\n\n支持模拟敲击、H1/相干、单模态及 2—4 阶联合拟合、候选推荐与扰动检查。\n新增 FRF/CSV 导出：曲线、拟合残差比较、参数及检查摘要，工程可保存重开。\n保留 FRF/CMP 导入及 USB-4431 原始电压采集。\n支持多测点工程、共同频率/阻尼、同轴相对实振型及结构连线动画。\nCMP 导出、完整自动选阶、多轴完整振型、真实传感器接入及实机验收待完成。",
            "关于模态测试",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }
}
