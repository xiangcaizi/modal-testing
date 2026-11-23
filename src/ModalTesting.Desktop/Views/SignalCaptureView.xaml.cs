using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;
public partial class SignalCaptureView : UserControl
{
    private bool? parametersExpanded;
    public SignalCaptureView() => InitializeComponent();
    private void ConfigureChannels_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { CanImport: true } model) return;
        var dialog = new SignalSetupWindow(model.CreateSignalSetupEditor()) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true && dialog.Result is { } setup) model.ApplySignalSetup(setup, dialog.CatalogResult);
    }
    private void RecentRecords_Click(object sender, RoutedEventArgs e)
    {
        var show = RecentRecordsPane.Visibility != Visibility.Visible;
        RecentRecordsPane.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ((Expander)RecentRecordsPane.Child).IsExpanded = show;
    }
    private void Workbench_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (PageSubtitle is not null) PageSubtitle.Visibility = ActualHeight < 600 ? Visibility.Collapsed : Visibility.Visible;
        if (IepeDetailsScroll is not null) IepeDetailsScroll.MaxHeight = ActualHeight < 600 ? 70 : 130;
        if (CaptureStatusScroll is not null) CaptureStatusScroll.MaxHeight = Math.Max(110, ActualHeight - 320);
        UpdateParameters();
    }
    private void ParametersToggle_Click(object sender, RoutedEventArgs e)
    {
        parametersExpanded = SettingsPane.Visibility != Visibility.Visible;
        UpdateParameters();
    }
    private void LivePlot_SizeChanged(object sender, SizeChangedEventArgs e)
    { if (DataContext is MainWindowViewModel model) model.SetSignalPreviewHeight(e.NewSize.Height); }
    private void UpdateParameters()
    {
        if (SettingsPane is null || ParametersToggle is null) return;
        var show = parametersExpanded ?? ActualWidth >= 950;
        SettingsPane.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        SettingsColumn.Width = new GridLength(show ? 260 : 0);
        SettingsGap.Width = new GridLength(show ? 12 : 0);
        ParametersToggle.Content = show ? "收起设置" : "显示设置";
    }
    private void RevealRecord_Click(object sender, RoutedEventArgs e)
    { if (DataContext is MainWindowViewModel m && !string.IsNullOrEmpty(m.SignalCapturePath)) SignalFileActions.Reveal(this, m.SignalCapturePath); }
    private void CopyRecordPath_Click(object sender, RoutedEventArgs e)
    { if (DataContext is MainWindowViewModel m) SignalFileActions.CopyPath(this, m.SignalCapturePath); }
    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { CanStartSignalRecording: true } model) return;
        var dialog = new SaveFileDialog { Title = model.IsLiveImpactMode ? "创建实时敲击记录（不覆盖已有文件）" : "创建连续信号记录（不覆盖已有文件）", Filter = "信号记录 (*.mtsignal)|*.mtsignal", DefaultExt = ".mtsignal",
            FileName = (model.IsLiveImpactMode ? "impact-" : "signal-") + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".mtsignal", AddExtension = true, OverwritePrompt = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        await model.StartSignalRecordingAsync(dialog.FileName);
    }
    private async void Open_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { CanImport: true } model) return;
        var dialog = new OpenFileDialog { Title = "打开信号记录", Filter = "信号记录 (*.mtsignal)|*.mtsignal", CheckFileExists = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await model.OpenSignalAsync(dialog.FileName);
    }
}
