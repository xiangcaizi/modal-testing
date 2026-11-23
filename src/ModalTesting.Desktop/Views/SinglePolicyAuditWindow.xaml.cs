using System.Windows;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;
public partial class SinglePolicyAuditWindow : Window
{
    private readonly CancellationTokenSource cancellation = new();
    public Task Loading { get; private set; } = Task.CompletedTask;
    public SinglePolicyAuditWindow(SinglePolicyAuditModel model)
    {
        InitializeComponent(); DataContext = model;
        Loaded += async (_, _) => { Loading = model.LoadAsync(cancellation.Token); await Loading; };
        Closed += (_, _) => { cancellation.Cancel(); DataContext = null; };
    }
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
}
