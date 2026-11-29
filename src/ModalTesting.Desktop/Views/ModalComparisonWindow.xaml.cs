using System.ComponentModel;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;

public partial class ModalComparisonWindow : Window, INotifyPropertyChanged
{
    public static RoutedUICommand ExportCurrentCommand { get; } = new("导出当前结果", nameof(ExportCurrentCommand), typeof(ModalComparisonWindow));
    public event PropertyChangedEventHandler? PropertyChanged;
    public ModalComparisonModel Model { get; }
    private int plotColumns = 2;
    private bool selectionQueued;
    private WindowState restoreState;
    private bool savingFromViewer;
    private string saveError = "";
    public string SaveError => saveError;
    public int PlotColumns => plotColumns;
    public ModalComparisonWindow(ModalComparisonModel model)
    {
        Model = model; InitializeComponent(); DataContext = Model;
        Model.PropertyChanged += ModelChanged;
        Model.Source.PropertyChanged += SaveStateChanged;
        scrollInput = Model.InputIdentity;
        PlotViewport.ScrollChanged += ViewerScrollChanged;
        StateChanged += (_, _) => { if (WindowState != WindowState.Minimized) restoreState = WindowState; };
        Closed += (_, _) => { Model.PropertyChanged -= ModelChanged; Model.Source.PropertyChanged -= SaveStateChanged; DataContext = null; Model.Dispose(); };
    }
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Model.Cards))
        {
            if (scrollInput != Model.InputIdentity) { scrollInput = Model.InputIdentity; scrollAnchor = null; }
            QueueScrollRestore(); UpdateColumns(); CommandManager.InvalidateRequerySuggested();
        }
        if (e.PropertyName is nameof(Model.Modes) or nameof(Model.SelectedMode) or nameof(Model.Results) or nameof(Model.SelectedResultKey)) QueueSelections();
    }
    private void QueueSelections()
    {
        if (selectionQueued) return;
        selectionQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            selectionQueued = false;
            if (!IsLoaded || !ReferenceEquals(DataContext, Model)) return;
            var result = Model.Results.FirstOrDefault(r => r.Key == Model.SelectedResultKey);
            var resultIndex = result is null ? -1 : CurrentResult.Items.IndexOf(result);
            if (CurrentResult.SelectedIndex != resultIndex)
                CurrentResult.SetCurrentValue(Selector.SelectedIndexProperty, resultIndex);
            var selected = Model.SelectedMode;
            if (ReferenceEquals(SelectedMode.SelectedItem, selected) && (selected is null || SelectedMode.SelectedIndex >= 0)) return;
            // A removed current item can leave WPF's replacement item present but SelectedIndex=-1.
            // Resolve against the current items after the binding updates. Keep SelectedItem bound.
            SelectedMode.SetCurrentValue(Selector.SelectedIndexProperty, selected is null ? -1 : SelectedMode.Items.IndexOf(selected));
        }));
    }
    private void WindowSizeChanged(object sender, SizeChangedEventArgs e) { QueueScrollRestore(); UpdateColumns(); }
    private void UpdateColumns()
    {
        var count = ActualWidth >= 1000 && Model.Cards.Count > 1 ? 2 : 1;
        if (count == plotColumns) return;
        plotColumns = count; PropertyChanged?.Invoke(this, new(nameof(PlotColumns)));
    }
    public void ShowForReview()
    {
        if (WindowState == WindowState.Minimized) WindowState = restoreState;
        if (!IsVisible) Show();
        QueueSelections();
        if (ShowActivated) Activate();
    }
    private void CanForwardProjectCommand(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = Owner is { IsVisible: true } owner && e.Command is RoutedCommand command && command.CanExecute(e.Parameter, owner);
        e.Handled = true;
    }
    private void ForwardProjectCommand(object sender, ExecutedRoutedEventArgs e)
    {
        if (Owner is { IsVisible: true } owner && e.Command is RoutedCommand command && command.CanExecute(e.Parameter, owner))
        {
            savingFromViewer = true; SetSaveError("");
            command.Execute(e.Parameter, owner);
            // A cancelled Save As dialog may return without starting a save operation.
            if (!Model.Source.IsBusy) savingFromViewer = false;
        }
        e.Handled = true;
    }
    private void SaveStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.ErrorMessage) && (savingFromViewer || Model.Source.ErrorMessage.Length == 0))
            SetSaveError(Model.Source.ErrorMessage);
        if (e.PropertyName == nameof(MainWindowViewModel.IsBusy) && !Model.Source.IsBusy) savingFromViewer = false;
    }
    private void SetSaveError(string value)
    {
        if (saveError == value) return;
        saveError = value; PropertyChanged?.Invoke(this, new(nameof(SaveError)));
    }
    private void CanExportCurrent(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = Owner is { IsVisible: true, IsEnabled: true } && !Model.Source.IsBusy && Model.Cards.Count > 0;
        e.Handled = true;
    }
    private void ExportCurrent(object sender, ExecutedRoutedEventArgs e)
    {
        e.Handled = true;
        if (Owner is not { IsVisible: true, IsEnabled: true } owner || !Model.PrepareExport()) return;
        // Keep curve form and frequency zoom available when the user returns from the export page.
        Hide();
        if (owner.ShowActivated) owner.Activate();
    }
    private void CloseWindow(object sender, ExecutedRoutedEventArgs e) { e.Handled = true; Close(); }
    private void ViewRangeKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
        Model.ApplyViewRangeCommand.Execute(null); e.Handled = true;
    }
}
