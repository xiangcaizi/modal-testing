using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;
public partial class SignalRegionsView : UserControl
{
    public SignalRegionsView() => InitializeComponent();
    private void Add_Click(object sender, RoutedEventArgs e) { if (DataContext is MainWindowViewModel m) m.AddSignalRegion(); }
    private void Update_Click(object sender, RoutedEventArgs e) { if (DataContext is MainWindowViewModel m) m.UpdateSignalRegion(); }
    private void Remove_Click(object sender, RoutedEventArgs e) { if (DataContext is MainWindowViewModel m) m.RemoveSignalRegion(); }
    private void Cancel_Click(object sender, RoutedEventArgs e) { if (DataContext is MainWindowViewModel m) m.StopSignalOperation(); }
    private async void Compute_Click(object sender, RoutedEventArgs e)
    { if (DataContext is MainWindowViewModel m) { await m.ComputeSignalRegionsAsync(); if (m.SignalBandComparison is not null) RegionPageSelector.SelectedIndex = 1; } }
    private void Sync_Click(object sender, RoutedEventArgs e) { if (DataContext is MainWindowViewModel m) m.SyncSignalSpectrum(); }
    private void Band_Click(object sender, RoutedEventArgs e) => RegionPageSelector.SelectedIndex = 1;
    private void ResetComparison_Click(object sender, RoutedEventArgs e)
    { if (DataContext is MainWindowViewModel model) model.ResetSignalComparisonZoom(); }
    private void Expand_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel { CanExpandSignalComparison: true } model)
            new SignalComparisonWindow(model) { Owner = Window.GetWindow(this) }.Show();
    }
    private void Show_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { CanRemoveSignalRegion: true } m) return;
        m.RecallSelectedSignalRegion();
        for (DependencyObject? parent = this; parent is not null; parent = VisualTreeHelper.GetParent(parent))
            if (parent is TabControl tabs) { tabs.SelectedIndex = 0; break; }
    }
    private async void Open_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { CanImport: true } m) return;
        var dialog = new OpenFileDialog { Title = "打开区段分析集合", Filter = "信号分析集合 (*.mtsignalset)|*.mtsignalset", CheckFileExists = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) { await m.OpenSignalRegionsAsync(dialog.FileName); RegionPageSelector.SelectedIndex = 0; }
    }
    private async void Locate_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { CanImport: true, HasPendingSignalCollection: true } m) return;
        var dialog = new OpenFileDialog { Title = "定位集合对应的原始记录", Filter = "信号记录 (*.mtsignal)|*.mtsignal", CheckFileExists = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await m.RelinkSignalCollectionAsync(dialog.FileName);
    }
    private async void Save_Click(object sender, RoutedEventArgs e) => await Save(false);
    private async void Export_Click(object sender, RoutedEventArgs e) => await Save(true);
    private async Task Save(bool comparison)
    {
        if (DataContext is not MainWindowViewModel m || (comparison ? !m.CanExportSignalComparison : !m.CanSaveSignalRegions)) return;
        var extension = comparison ? ".csv" : ".mtsignalset";
        var dialog = new SaveFileDialog { Title = comparison ? "导出区段比较" : "保存区段分析集合", Filter = comparison ? "CSV 数据 (*.csv)|*.csv" : "信号分析集合 (*.mtsignalset)|*.mtsignalset",
            DefaultExt = extension, AddExtension = true, OverwritePrompt = true, FileName = Path.GetFileNameWithoutExtension(m.SignalFilePath) + "-regions" + extension };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await m.SaveSignalRegionsAsync(dialog.FileName, comparison);
    }
}
