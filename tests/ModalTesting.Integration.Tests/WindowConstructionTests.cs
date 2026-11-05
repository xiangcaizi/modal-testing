using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;

namespace ModalTesting.Integration.Tests;

public sealed class WindowConstructionTests
{
    [Fact]
    public Task MainWindowAndAllPageResourcesLoadOnStaThread() => OnDispatcher(() =>
    {
        var window = new MainWindow();
        Assert.IsType<MainWindowViewModel>(window.DataContext);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task BoundRecordTableKeepsSelectionAfterAcceptRejectAndUndo() => OnDispatcher(async () =>
    {
        var model = new MainWindowViewModel();
        var grid = new DataGrid { DataContext = model, AutoGenerateColumns = false };
        grid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.ImpactRows)));
        grid.SetBinding(Selector.SelectedItemProperty, new Binding(nameof(model.SelectedImpact)) { Mode = BindingMode.TwoWay });
        await model.CaptureSimulationAsync(false);
        var id = model.SelectedImpact!.Entry.Record.Id;
        Assert.Same(model.SelectedImpact, grid.SelectedItem);
        foreach (var command in new[] { model.AcceptImpactCommand, model.RejectImpactCommand, model.ResetImpactReviewCommand })
        {
            command.Execute(null);
            await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.NotNull(model.SelectedImpact);
            Assert.Equal(id, model.SelectedImpact.Entry.Record.Id);
            Assert.Same(model.SelectedImpact, grid.SelectedItem);
            Assert.True(model.ReplayImpactCommand.CanExecute(null));
        }
        BindingOperations.ClearAllBindings(grid);
    });

    private static async Task OnDispatcher(Func<Task> action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            dispatcher.BeginInvoke(new Action(async () =>
            {
                try { await action(); completion.SetResult(); }
                catch (Exception error) { completion.SetException(error); }
                finally { dispatcher.BeginInvokeShutdown(DispatcherPriority.Background); }
            }));
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }
}
