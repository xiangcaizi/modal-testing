using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;

namespace ModalTesting.Desktop.Views;
public partial class AnalysisVersionsWindow : Window, INotifyPropertyChanged
{
    private readonly MainWindowViewModel model;
    public AnalysisVersionsWindow(MainWindowViewModel model, bool singleResponse)
    {
        this.model = model; SingleResponse = singleResponse; InitializeComponent(); DataContext = model;
        model.PropertyChanged += ModelChanged;
        Closed += (_, _) => { model.PropertyChanged -= ModelChanged; VersionPlotView.Model = null; DataContext = null; };
    }
    public bool SingleResponse { get; }
    public string WorkingSummary => SingleResponse ? model.SingleVersionSaveTarget : model.SharedVersionSaveTarget;
    public bool CanSaveWorking => (SingleResponse ? model.SaveSingleAnalysisVersionCommand : model.SaveAnalysisVersionCommand).CanExecute(null);
    public event PropertyChangedEventHandler? PropertyChanged;
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        PropertyChanged?.Invoke(this, new(nameof(WorkingSummary))); PropertyChanged?.Invoke(this, new(nameof(CanSaveWorking)));
    }
    private void SaveWorking(object sender, RoutedEventArgs e)
    { if (SingleResponse) model.SaveSingleAnalysisVersion(); else model.SaveAnalysisVersion(); }
    private void LoadCopy(object sender, RoutedEventArgs e) { if (model.LoadAnalysisVersion()) Close(); }
    private void DeleteVersion(object sender, RoutedEventArgs e) => model.DeleteAnalysisVersion(message => MessageBox.Show(this, message, "删除分析版本", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
    private void ResetVersionZoom(object sender, RoutedEventArgs e) => model.ResetVersionZoom();
    public Window CreateEnlargedPlotWindow()
    {
        var snapshot = model.CreateVersionPlotSnapshot();
        var panel = new DockPanel { Margin = new Thickness(16) };
        var text = new TextBlock { Text = $"历史 A：{model.VersionA?.Name}\n{model.VersionAOrigin}\n历史 B：{model.VersionB?.Name}\n{model.VersionBOrigin}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(text, Dock.Top); panel.Children.Add(text);
        panel.Children.Add(new OxyPlot.Wpf.PlotView { Model = snapshot });
        return new Window { Title = "历史版本图表 · 打开时的快照", Width = 1080, Height = 720, MinWidth = 640, MinHeight = 480, Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, FontFamily = FontFamily, Content = panel };
    }
    private void EnlargePlot(object sender, RoutedEventArgs e) { if (model.CanCompareSingleCurves) CreateEnlargedPlotWindow().ShowDialog(); }
    private async void ExportVersion(object sender, RoutedEventArgs e) => await Export("version");
    private async void ExportComparison(object sender, RoutedEventArgs e) => await Export("parameters");
    private async void ExportCurves(object sender, RoutedEventArgs e) => await Export("curves");
    private async void ExportCandidates(object sender, RoutedEventArgs e) => await Export("candidates");
    private async Task Export(string kind)
    {
        if (model.IsBusy || model.VersionA is null) return;
        var content = (ExportKind.SelectedItem as ExportContentOption)?.Kind ?? ExportContent.Stability;
        var dialog = new SaveFileDialog { Filter = "CSV 表格|*.csv", DefaultExt = ".csv", AddExtension = true, OverwritePrompt = true, FileName = "历史版本-" + kind + ".csv" };
        if (dialog.ShowDialog(this) != true) return;
        if (kind is "curves" or "candidates") await model.ExportSingleVersionComparisonAsync(dialog.FileName, kind == "candidates", overwrite: true);
        else await model.ExportAnalysisVersionAsync(dialog.FileName, content, comparison: kind == "parameters", overwrite: true);
    }
}
