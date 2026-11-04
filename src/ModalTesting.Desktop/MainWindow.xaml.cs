using System.Windows;

namespace ModalTesting.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void About_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            this,
            "模态测试 · 基础工程预览\n\n用于敲击采集与模态分析的独立开发项目。\n当前版本尚未实现采集和分析功能。",
            "关于模态测试",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }
}
