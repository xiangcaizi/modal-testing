using System.ComponentModel;
using System.Windows;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;

public partial class CommonComparisonWindow : Window, INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public CommonComparisonModel Model { get; }
    private int plotColumns = 2;
    public int PlotColumns => plotColumns;
    public CommonComparisonWindow(MainWindowViewModel source)
    {
        Model = new(source); InitializeComponent(); DataContext = Model;
        Closed += (_, _) => { DataContext = null; Model.Dispose(); };
    }
    private void WindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var count = ActualWidth >= 1000 ? 2 : 1;
        if (count == plotColumns) return;
        plotColumns = count; PropertyChanged?.Invoke(this, new(nameof(PlotColumns)));
    }
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
}
