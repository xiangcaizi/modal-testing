using System.ComponentModel;
using System.Windows;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;

public partial class ModalComparisonWindow : Window, INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public ModalComparisonModel Model { get; }
    private int plotColumns = 2;
    public int PlotColumns => plotColumns;
    public ModalComparisonWindow(ModalComparisonModel model)
    {
        Model = model; InitializeComponent(); DataContext = Model;
        Model.PropertyChanged += ModelChanged;
        Closed += (_, _) => { Model.PropertyChanged -= ModelChanged; DataContext = null; Model.Dispose(); };
    }
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName == nameof(Model.Cards)) UpdateColumns(); }
    private void WindowSizeChanged(object sender, SizeChangedEventArgs e) => UpdateColumns();
    private void UpdateColumns()
    {
        foreach (var card in Model.Cards) card.Resize(ActualHeight);
        var count = ActualWidth >= 1000 && Model.Cards.Count > 1 ? 2 : 1;
        if (count == plotColumns) return;
        plotColumns = count; PropertyChanged?.Invoke(this, new(nameof(PlotColumns)));
    }
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
}
