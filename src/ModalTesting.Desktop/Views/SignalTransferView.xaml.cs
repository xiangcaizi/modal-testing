using System.Windows;
using System.Windows.Controls;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;
public partial class SignalTransferView : UserControl
{
    private SignalTransferEditorModel? Editor => DataContext as SignalTransferEditorModel;
    public SignalTransferView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => { TransferTabs.SelectedIndex = Editor?.HasResults == true ? 2 : 0; ImpactTabs.SelectedIndex = Editor?.IsSaved == true ? 1 : 0; };
    }
    public SignalTransferView(SignalTransferEditorModel editor) : this() => DataContext = editor;
    private async void Compute_Click(object sender, RoutedEventArgs e)
    { if (Editor is { } editor) { await editor.Owner.ComputeSignalTransferAsync(editor); if (ReferenceEquals(Editor, editor) && editor.HasResults) TransferTabs.SelectedIndex = 2; } }
    private void Add_Click(object sender, RoutedEventArgs e)
    { if (Editor is { } editor && !editor.Owner.AddSignalTransferMeasurements(editor, false)) TransferTabs.SelectedIndex = 3; }
    private async void DetectImpacts_Click(object sender, RoutedEventArgs e)
    { if (Editor is { } editor) { await editor.Owner.DetectSignalImpactsAsync(editor); if (ReferenceEquals(Editor, editor) && editor.ImpactRows.Count > 0) ImpactTabs.SelectedIndex = 1; } }
    private void AcceptClean_Click(object sender, RoutedEventArgs e) => Editor?.AcceptCleanImpacts();
    private void AcceptImpact_Click(object sender, RoutedEventArgs e) => Editor?.DecideImpact(true);
    private void RejectImpact_Click(object sender, RoutedEventArgs e) => Editor?.DecideImpact(false);
    private async void PreviewImpact_Click(object sender, RoutedEventArgs e)
    { if (Editor is { } editor) { await editor.Owner.PreviewSignalImpactAsync(editor); if (ReferenceEquals(Editor, editor) && editor.ImpactPlot is not null) ImpactTabs.SelectedIndex = 2; } }
    private void Cancel_Click(object sender, RoutedEventArgs e) => Editor?.Owner.StopSignalOperation();
    private void Back_Click(object sender, RoutedEventArgs e) { if (Editor is { } editor) editor.Owner.SelectedTab = 10; }
}
