using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
namespace ModalTesting.Desktop.Views;
public partial class AnalysisVersionsPanel : UserControl
{
    public AnalysisVersionsPanel() => InitializeComponent();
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
            await vm.ExportAnalysisVersionAsync(dialog.FileName, Enum.Parse<ExportContent>((string)((ComboBoxItem)ExportKind.SelectedItem).Tag), comparison, overwrite: true);
    }
}
