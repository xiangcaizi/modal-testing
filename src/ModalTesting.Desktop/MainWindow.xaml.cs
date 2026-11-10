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
    private bool? navigationExpanded;

    public MainWindow() : this(new MainWindowViewModel())
    {
        Loaded += InitializeSignalWorkspace;
    }

    private async void InitializeSignalWorkspace(object sender, RoutedEventArgs e)
    {
        Loaded -= InitializeSignalWorkspace;
        await viewModel.InitializeSignalWorkspaceAsync(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ModalTesting", "signal-workspace.json"));
    }

    public MainWindow(MainWindowViewModel model)
    {
        viewModel = model ?? throw new ArgumentNullException(nameof(model));
        InitializeComponent();
        DataContext = viewModel;
        SourceInitialized += (_, _) =>
        {
            // Logical work-area dimensions already account for the system scale factor.
            var area = SystemParameters.WorkArea;
            MinWidth = Math.Min(MinWidth, area.Width);
            MinHeight = Math.Min(MinHeight, area.Height);
            Width = Math.Min(Width, area.Width);
            Height = Math.Min(Height, area.Height);
        };
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainWindowViewModel.CanImport) or nameof(MainWindowViewModel.CanExport)) CommandManager.InvalidateRequerySuggested();
        };
    }

    private void Workbench_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateNavigation();
    private void DeleteMeasurement_Click(object sender, RoutedEventArgs e) => viewModel.DeleteCurrentMeasurement(message =>
        MessageBox.Show(this, message, "删除频响项", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes);
    private void ImportMenu_Click(object sender, RoutedEventArgs e)
    {
        var button = (System.Windows.Controls.Button)sender;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        button.ContextMenu.IsOpen = true;
    }
    private void NavigationToggle_Click(object sender, RoutedEventArgs e)
    {
        navigationExpanded = NavigationPane.Visibility != Visibility.Visible;
        UpdateNavigation();
    }
    private void UpdateNavigation()
    {
        if (NavigationPane is null || NavigationToggle is null) return;
        var expanded = navigationExpanded ?? WorkbenchRoot.ActualWidth >= 1100;
        NavigationPane.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        NavigationToggle.Content = expanded ? "收起导航" : "展开导航";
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
        viewModel.CancelMultiMode(); viewModel.CancelAdvanced();
        viewModel.CancelSharedModal();
        viewModel.CancelVoltage();
        viewModel.StopSignalOperation();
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
        viewModel.CancelMultiMode(); viewModel.CancelAdvanced();
        viewModel.CancelSharedModal();
        viewModel.CancelExport();
        viewModel.PauseStructureAnimation();
        viewModel.StopSignalOperation();
        viewModel.DisposeSignals();
        base.OnClosed(e);
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void About_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            this,
            $"模态测试 {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}\n\n支持实测信号录制、敲击识别、H1/相干、单模态及 2—4 阶联合拟合、候选推荐与扰动检查。\n支持多测点共同模态、相对振型动画、工程保存及 PDF/PNG/FRF/CSV 输出。\n支持连续电压记录、手动停止保存、时域、FFT、功率谱/PSD、统计量和方案复算。\n支持按通道设置传感器灵敏度，后处理换算为 N、g 或 m/s²。\n支持波形细节、图上选段、计算前预览和处理进度与取消。\n支持最近记录、自动草稿恢复、计算前保存方案及原始文件定位。\n支持原始电压质量检查、频谱峰值、A/B 固定游标与工作区多实例保护。\n支持采集磁盘空间保护、命名区段、统计与频谱比较、分析集合和比较 CSV。\n支持 PSD 频段均方值/RMS、占比与参考变化、频谱参数同步及独立图表快照。\n原始记录与实时采集保持电压 V；连续采集支持按通道设置 IEPE 和 AC/DC。\n传感器供电与实物标定的实机验收、连续采集实机验收、CMP 导出及多轴完整振型待完成。",
            "关于模态测试",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }
}
