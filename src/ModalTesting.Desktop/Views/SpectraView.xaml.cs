using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;

public partial class SpectraView : UserControl
{
    public SpectraView()
    {
        InitializeComponent();
        ResultTableSort.Enable(SpectralTable);
        ResultTableCopy.Enable(SpectralTable, text => SpectralCopyStatus.Text = text);
        DataContextChanged += (_, args) =>
        {
            if (args.OldValue is MainWindowViewModel previous)
                PropertyChangedEventManager.RemoveHandler(previous, OnSpectraChanged, nameof(MainWindowViewModel.HasSpectra));
            if (args.NewValue is MainWindowViewModel current)
                PropertyChangedEventManager.AddHandler(current, OnSpectraChanged, nameof(MainWindowViewModel.HasSpectra));
            ShowEmptyStateIfNeeded();
        };
    }

    private void OnSpectraChanged(object? sender, PropertyChangedEventArgs args) => ShowEmptyStateIfNeeded();

    // Invalidating data while its tab is selected must return to the recalculation guidance.
    private void ShowEmptyStateIfNeeded()
    {
        if (DataContext is not MainWindowViewModel { HasSpectra: true }) SpectralTabs.SelectedIndex = 0;
    }
}
