using System.ComponentModel;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;

public partial class ModalComparisonWindow : Window, INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public ModalComparisonModel Model { get; }
    private int plotColumns = 2;
    private bool modeSelectionQueued;
    public int PlotColumns => plotColumns;
    public ModalComparisonWindow(ModalComparisonModel model)
    {
        Model = model; InitializeComponent(); DataContext = Model;
        Model.PropertyChanged += ModelChanged;
        Closed += (_, _) => { Model.PropertyChanged -= ModelChanged; DataContext = null; Model.Dispose(); };
    }
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Model.Cards)) UpdateColumns();
        if (e.PropertyName is nameof(Model.Modes) or nameof(Model.SelectedMode)) QueueModeSelection();
    }
    private void QueueModeSelection()
    {
        if (modeSelectionQueued) return;
        modeSelectionQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            modeSelectionQueued = false;
            if (!IsLoaded || !ReferenceEquals(DataContext, Model)) return;
            var selected = Model.SelectedMode;
            if (ReferenceEquals(SelectedMode.SelectedItem, selected) && (selected is null || SelectedMode.SelectedIndex >= 0)) return;
            // A removed current item can leave WPF's replacement item present but SelectedIndex=-1.
            // Resolve against the current items after the binding updates. Keep SelectedItem bound.
            SelectedMode.SetCurrentValue(Selector.SelectedIndexProperty, selected is null ? -1 : SelectedMode.Items.IndexOf(selected));
        }));
    }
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
