using System.Windows.Controls;
using System.ComponentModel;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;

public partial class ModalParametersView : UserControl
{
    private MainWindowViewModel? observed;
    private bool following;
    public ModalParametersView()
    {
        InitializeComponent();
        foreach (var table in new[] { SiParameters, OriginalParameters, ShapeCoefficients }) ResultTableSort.Enable(table);
        ResultTableFocus.Enable(SiParameters); ResultTableFocus.Enable(OriginalParameters);
        ResultTableCopy.Enable(SiParameters, text => SiCopyStatus.Text = text);
        ResultTableCopy.Enable(OriginalParameters, text => OriginalCopyStatus.Text = text);
        ResultTableCopy.Enable(ShapeCoefficients, text => ShapeCopyStatus.Text = text);
        Loaded += (_, _) => Observe();
        DataContextChanged += (_, _) => Observe();
        Unloaded += (_, _) => { if (observed is not null) observed.PropertyChanged -= SourceChanged; observed = null; };
    }
    private void Observe()
    {
        if (observed is not null) observed.PropertyChanged -= SourceChanged;
        observed = DataContext as MainWindowViewModel;
        if (observed is not null) observed.PropertyChanged += SourceChanged;
        FollowMode();
    }
    private void SourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainWindowViewModel.SelectedMode) or nameof(MainWindowViewModel.ModalRows)) FollowMode();
    }
    private void FollowMode()
    {
        following = true;
        try { ResultTableFocus.Follow(SiParameters, observed?.SelectedMode); ResultTableFocus.Follow(OriginalParameters, observed?.SelectedMode); }
        finally { following = false; }
    }
    private void ParameterCellChanged(object? sender, EventArgs e)
    {
        if (!following && DataContext is MainWindowViewModel vm && sender is DataGrid { CurrentCell.Item: ModalParameterRow row }) vm.SelectedMode = row;
    }
    private void ShapeModeChanged(object sender, SelectionChangedEventArgs e)
    {
        // Replacing the imported rows temporarily clears the ComboBox; that is not a user request to clear the mode.
        if (DataContext is MainWindowViewModel vm && ShapeModeSelector.SelectedItem is ModalParameterRow row) vm.SelectedMode = row;
    }
}
