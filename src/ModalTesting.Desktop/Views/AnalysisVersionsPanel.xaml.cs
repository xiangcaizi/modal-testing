using System.Windows;
using System.ComponentModel;
using System.Windows.Controls;
using Microsoft.Win32;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
namespace ModalTesting.Desktop.Views;
public partial class AnalysisVersionsPanel : UserControl
{
    private MainWindowViewModel? observedModel;
    public AnalysisVersionsPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Observe(DataContext as MainWindowViewModel);
        Loaded += (_, _) => Observe(DataContext as MainWindowViewModel);
        Unloaded += (_, _) => { Observe(null); VersionPlotView.Model = null; };
        VersionPlotView.IsVisibleChanged += (_, _) => UpdateVersionPlot();
    }
    private void Observe(MainWindowViewModel? model)
    {
        if (observedModel != model)
        {
            if (observedModel is not null) observedModel.PropertyChanged -= ModelChanged;
            observedModel = model;
            if (observedModel is not null) observedModel.PropertyChanged += ModelChanged;
        }
        UpdateVersionPlot();
    }
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName == nameof(MainWindowViewModel.VersionPlot)) UpdateVersionPlot(); }
    private void UpdateVersionPlot()
    {
        // The single-response and shared pages reuse this panel. OxyPlot permits one visible owner.
        var plot = VersionPlotView.IsVisible ? observedModel?.VersionPlot : null;
        if (ReferenceEquals(VersionPlotView.Model, plot)) return;
        if (plot?.PlotView is OxyPlot.Wpf.PlotView previous && !ReferenceEquals(previous, VersionPlotView)) previous.Model = null;
        VersionPlotView.Model = plot;
    }
    public static readonly DependencyProperty SingleResponseProperty = DependencyProperty.Register(nameof(SingleResponse), typeof(bool), typeof(AnalysisVersionsPanel), new PropertyMetadata(false));
    public bool SingleResponse { get => (bool)GetValue(SingleResponseProperty); set => SetValue(SingleResponseProperty, value); }
    public void Expand() => VersionsSection.IsExpanded = true;
    private void ResetVersionZoom(object sender, RoutedEventArgs e) { if (DataContext is MainWindowViewModel vm) vm.ResetVersionZoom(); }
    private void FocusVersionPlot(object sender, RoutedEventArgs e) => VersionPlotView.BringIntoView();
    private async void ExportCurves(object sender, RoutedEventArgs e) => await ExportSingle(false);
    private async void ExportCandidates(object sender, RoutedEventArgs e) => await ExportSingle(true);
    private async Task ExportSingle(bool candidates)
    {
        if (DataContext is not MainWindowViewModel { IsBusy: false } vm) return;
        var dialog = new SaveFileDialog { Filter = "CSV 表格|*.csv", DefaultExt = ".csv", AddExtension = true, OverwritePrompt = true, FileName = candidates ? "版本候选状态对照.csv" : "版本曲线对照.csv" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await vm.ExportSingleVersionComparisonAsync(dialog.FileName, candidates, overwrite: true);
    }
    private void DeleteVersion(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm) vm.DeleteAnalysisVersion(message => MessageBox.Show(Window.GetWindow(this), message, "删除分析版本", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
    }
    private async void ExportVersion(object sender, RoutedEventArgs e) => await Export(false);
    private async void ExportComparison(object sender, RoutedEventArgs e) => await Export(true);
    private async Task Export(bool comparison)
    {
        if (DataContext is not MainWindowViewModel { IsBusy: false, VersionA: not null } vm) return;
        var dialog = new SaveFileDialog { Filter = "CSV 表格|*.csv", DefaultExt = ".csv", AddExtension = true, OverwritePrompt = true, FileName = comparison ? "分析版本对照.csv" : "分析版本.csv" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
            await vm.ExportAnalysisVersionAsync(dialog.FileName, (ExportKind.SelectedItem as ExportContentOption)?.Kind ?? ExportContent.Stability, comparison, overwrite: true);
    }
}
