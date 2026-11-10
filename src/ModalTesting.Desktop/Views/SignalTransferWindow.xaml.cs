using System.ComponentModel;
using System.Windows;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;
public partial class SignalTransferWindow : Window
{
    private readonly SignalTransferEditorModel editor;
    public SignalTransferWindow(SignalTransferEditorModel editor)
    { InitializeComponent(); this.editor = editor; DataContext = editor; if (editor.IsSaved) { TransferTabs.SelectedIndex = 2; ImpactTabs.SelectedIndex = 1; } Closing += OnClosing; }
    private async void Compute_Click(object sender, RoutedEventArgs e)
    { await editor.Owner.ComputeSignalTransferAsync(editor); if (editor.HasResults) TransferTabs.SelectedIndex = 2; }
    private void Add_Click(object sender, RoutedEventArgs e)
    { if (editor.Owner.AddSignalTransferMeasurements(editor)) Close(); else TransferTabs.SelectedIndex = 3; }
    private async void DetectImpacts_Click(object sender, RoutedEventArgs e)
    { await editor.Owner.DetectSignalImpactsAsync(editor); if (editor.ImpactRows.Count > 0) ImpactTabs.SelectedIndex = 1; }
    private void AcceptClean_Click(object sender, RoutedEventArgs e) => editor.AcceptCleanImpacts();
    private void AcceptImpact_Click(object sender, RoutedEventArgs e) => editor.DecideImpact(true);
    private void RejectImpact_Click(object sender, RoutedEventArgs e) => editor.DecideImpact(false);
    private async void PreviewImpact_Click(object sender, RoutedEventArgs e)
    { await editor.Owner.PreviewSignalImpactAsync(editor); if (editor.ImpactPlot is not null) ImpactTabs.SelectedIndex = 2; }
    private void Cancel_Click(object sender, RoutedEventArgs e) => editor.Owner.StopSignalOperation();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void OnClosing(object? sender, CancelEventArgs e)
    { if (!editor.Busy) return; e.Cancel = true; editor.Owner.StopSignalOperation(); editor.Message = "正在取消计算；完成后可关闭窗口。"; }
}
