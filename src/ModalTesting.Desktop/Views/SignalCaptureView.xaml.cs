using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;
public partial class SignalCaptureView : UserControl
{
    public SignalCaptureView() => InitializeComponent();
    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { CanStartSignalRecording: true } model) return;
        var dialog = new SaveFileDialog { Title = "创建连续信号记录（不覆盖已有文件）", Filter = "信号记录 (*.mtsignal)|*.mtsignal", DefaultExt = ".mtsignal",
            FileName = "signal-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".mtsignal", AddExtension = true, OverwritePrompt = true };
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
