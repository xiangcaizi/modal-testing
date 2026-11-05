using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;
using System.Windows;
using ModalTesting.Desktop.Views;
using OxyPlot.Wpf;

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

    [Fact]
    public Task InvalidatedSpectraHidePlotControlsBeforeRecomputation() => OnDispatcher(async () =>
    {
        var model = new MainWindowViewModel(); var view = new SpectraView { DataContext = model };
        view.Measure(new Size(900, 600)); view.Arrange(new Rect(0, 0, 900, 600));
        var h1 = Assert.IsType<PlotView>(view.FindName("H1View"));
        var coherence = Assert.IsType<PlotView>(view.FindName("CoherenceView"));
        await model.CaptureSimulationAsync(false); model.AcceptImpactCommand.Execute(null); await model.ComputeSpectraAsync();
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Equal(Visibility.Visible, h1.Visibility); Assert.Equal(Visibility.Visible, coherence.Visibility);
        Assert.Same(model.H1Plot, h1.Model);
        model.ResetImpactReviewCommand.Execute(null);
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Equal(Visibility.Collapsed, h1.Visibility); Assert.Equal(Visibility.Collapsed, coherence.Visibility);
        Assert.Null(h1.Model); Assert.Null(coherence.Model);
    });

    [Fact]
    public Task SpectralFitBindingsRestoreCurvesThenHideThemOnInvalidation() => OnDispatcher(async () =>
    {
        var model = new MainWindowViewModel(); var view = new SpectraView { DataContext = model };
        view.Measure(new Size(900, 600)); view.Arrange(new Rect(0, 0, 900, 600));
        var overlay = Assert.IsType<PlotView>(view.FindName("SpectralFitView"));
        var residual = Assert.IsType<PlotView>(view.FindName("SpectralFitResidualView"));
        await model.CaptureSimulationAsync(false); model.AcceptImpactCommand.Execute(null);
        await model.ComputeSpectraAsync(); await model.FitSpectraAsync(); Assert.False(model.HasError, model.ErrorMessage);
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Same(model.SpectralFitPlot, overlay.Model); Assert.NotNull(overlay.Model); Assert.NotNull(residual.Model);
        Assert.Equal(Visibility.Visible, ((StackPanel)overlay.Parent).Visibility);
        model.ResetImpactReviewCommand.Execute(null); await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Null(overlay.Model); Assert.Null(residual.Model);
        Assert.Equal(Visibility.Collapsed, ((StackPanel)overlay.Parent).Visibility);
        view.DataContext = null;
    });

    [Fact]
    public Task JointResultBindingsDisappearWhenSourceChanges() => OnDispatcher(async () =>
    {
        var model = new MainWindowViewModel(); var view = new MultiModeView { DataContext = model };
        view.Measure(new Size(900, 600)); view.Arrange(new Rect(0, 0, 900, 600));
        var plot = Assert.IsType<PlotView>(view.FindName("JointOverlay"));
        var panel = Assert.IsType<StackPanel>(view.FindName("ResultPanel"));
        await model.ImportAsync(System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", "overlapping-modes.frf"), _ => null);
        await model.FitMultiModeAsync(); Assert.False(model.HasError, model.ErrorMessage);
        await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.NotNull(plot.Model); Assert.Equal(Visibility.Visible, panel.Visibility);
        model.NewProject(); await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Null(plot.Model); Assert.Equal(Visibility.Collapsed, panel.Visibility); view.DataContext = null;
    });

    [Fact]
    public Task AutomaticCommandAndAssessmentTableBindOnStaThread() => OnDispatcher(async () =>
    {
        var model = new MainWindowViewModel(); var view = new MultiModeView { DataContext = model };
        view.Measure(new Size(900, 700)); view.Arrange(new Rect(0, 0, 900, 700));
        var button = Assert.IsType<Button>(view.FindName("AutoAnalyzeButton"));
        var table = Assert.IsType<DataGrid>(view.FindName("ChecksTable"));
        await model.ImportAsync(System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", "overlapping-modes.frf"), _ => null);
        await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.Same(model.AutoMultiModeCommand, button.Command);
        button.Command.Execute(null);
        Assert.True(model.IsBusy);
        while (model.IsBusy) await Task.Delay(20);
        await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.False(model.HasError, model.ErrorMessage); Assert.Equal(4, table.Items.Count);
        model.NewProject(); await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.Empty(table.Items); view.DataContext = null;
    });

    [Fact]
    public Task ExportSelectionsAndAvailabilityBindToCurrentResults() => OnDispatcher(async () =>
    {
        var model = new MainWindowViewModel(); var view = new ExportView { DataContext = model };
        view.Measure(new Size(700, 600)); view.Arrange(new Rect(0, 0, 700, 600));
        var sources = Assert.IsType<ComboBox>(view.FindName("Sources")); var contents = Assert.IsType<ComboBox>(view.FindName("Contents"));
        var button = Assert.IsType<Button>(view.FindName("SaveExportButton"));
        Assert.Same(MainWindow.ExportResultsCommand, button.Command); Assert.Empty(sources.Items);
        await model.ImportAsync(System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", "overlapping-modes.frf"), _ => null);
        await model.AssistMultiModeAsync(); await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Equal(2, sources.Items.Count); sources.SelectedItem = model.ExportSources.Single(s => s.Kind == ModalTesting.Storage.Exports.ExportSource.JointFit);
        await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.Equal(4, contents.Items.Count); Assert.False(model.CanEditExportRange);
        model.ClearMultiModeCommand.Execute(null); await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.Single(sources.Items); Assert.Single(contents.Items);
        var window = new MainWindow(model);
        Assert.True(MainWindow.ExportResultsCommand.CanExecute(null, window));
        model.NewProject(); await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.Empty(sources.Items); Assert.False(button.IsEnabled); view.DataContext = null;
        Assert.False(MainWindow.ExportResultsCommand.CanExecute(null, window)); window.Close();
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
