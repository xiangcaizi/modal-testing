using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ModalTesting.Desktop.ViewModels;
using OxyPlot.Wpf;

namespace ModalTesting.Desktop.Views;

public sealed class SignalComparisonWindow : Window
{
    public SignalComparisonWindow(MainWindowViewModel model)
    {
        Title = "区段频谱 · 打开时的结果快照"; Width = 1000; Height = 680; MinWidth = 680; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Brushes.White;
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"); FontSize = 13;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/ModalTesting.Desktop;component/Themes/Workbench.xaml", UriKind.Relative) });
        var root = new DockPanel { Margin = new Thickness(20), Background = Brushes.White };
        var description = new TextBlock { Text = model.SignalRecordTitle + "\n" + model.SignalIntegrity + "\n" + model.SignalComparisonStatus + "\n" +
            (model.SignalBandError.Length > 0 ? model.SignalBandError : model.SignalBandStatus), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) };
        DockPanel.SetDock(description, Dock.Top); root.Children.Add(description);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var reset = new Button { Name = "ResetComparisonZoom", Content = "重置缩放", Margin = new Thickness(0, 0, 8, 0) };
        var close = new Button { Content = "关闭图表" };
        actions.Children.Add(reset); actions.Children.Add(close);
        close.Click += (_, _) => Close(); DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);
        var plot = new PlotView { Name = "ComparisonSpectrumPlot", Model = model.CreateSignalComparisonDetailPlot() };
        reset.Click += (_, _) => { plot.Model.ResetAllAxes(); plot.Model.InvalidatePlot(false); };
        System.Windows.Automation.AutomationProperties.SetName(plot, "区段频谱快照"); root.Children.Add(plot); Content = root;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }
}
