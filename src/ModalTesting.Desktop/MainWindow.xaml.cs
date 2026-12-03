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
            $"模态测试 {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}\n\n信号采集与后处理 · 敲击 H1 · 单条及共同模态识别\n\nCopyright © 2026 xiangcaizi and contributors\n按 GNU GPL v3（GPL-3.0-only）发布，可在许可证条件下使用、修改和再分发；本软件不提供任何担保。\n完整许可证见软件目录 LICENSE，第三方声明见 THIRD-PARTY-NOTICES.md。\n\n源代码与对应版本：\nhttps://github.com/xiangcaizi/modal-testing",
            "关于模态测试",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }
}
