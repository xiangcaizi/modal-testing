using System.Windows;
using System.Windows.Controls;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;

public partial class RefinementChangesTable : UserControl
{
    public RefinementChangesTable()
    {
        InitializeComponent();
        ResultTableCopy.Enable(Table, text => CopyStatus.Text = text);
        ResultTableSort.Enable(Table);
    }
    public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(nameof(Rows),
        typeof(IReadOnlyList<SharedRefinementRow>), typeof(RefinementChangesTable));
    public IReadOnlyList<SharedRefinementRow>? Rows
    {
        get => (IReadOnlyList<SharedRefinementRow>?)GetValue(RowsProperty);
        set => SetValue(RowsProperty, value);
    }
}
