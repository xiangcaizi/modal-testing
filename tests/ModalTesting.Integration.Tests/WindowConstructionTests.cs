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
        await model.CaptureFixtureAsync(false);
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
        await model.CaptureFixtureAsync(false); model.AcceptImpactCommand.Execute(null); await model.ComputeSpectraAsync();
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Equal(Visibility.Visible, h1.Visibility); Assert.Equal(Visibility.Visible, coherence.Visibility);
        Assert.Same(model.H1Plot, h1.Model);
        var tabs = Assert.IsType<TabControl>(view.FindName("SpectralTabs"));
        tabs.SelectedIndex = 1;
        model.ResetImpactReviewCommand.Execute(null);
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Equal(0, tabs.SelectedIndex);
        Assert.Equal(Visibility.Collapsed, h1.Visibility); Assert.Equal(Visibility.Collapsed, coherence.Visibility);
        Assert.Null(h1.Model); Assert.Null(coherence.Model);
    });

    [Fact]
    public Task SpectralFitBindingsRestoreCurvesThenHideThemOnInvalidation() => OnDispatcher(async () =>
    {
        var model = new MainWindowViewModel(); var view = new ModalAnalysisView { DataContext = model };
        view.Measure(new Size(900, 600)); view.Arrange(new Rect(0, 0, 900, 600));
        var overlay = Assert.IsType<PlotView>(view.FindName("ResultPlot"));
        var residual = Assert.IsType<PlotView>(view.FindName("ResidualPlot"));
        await model.CaptureFixtureAsync(false); model.AcceptImpactCommand.Execute(null);
        await model.ComputeSpectraAsync(); await model.FitSpectraAsync(); Assert.False(model.HasError, model.ErrorMessage);
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Same(model.AnalysisResultPlot, overlay.Model); Assert.NotNull(overlay.Model); Assert.NotNull(residual.Model);
        Assert.Equal(Visibility.Visible, ((StackPanel)overlay.Parent).Visibility);
        model.ResetImpactReviewCommand.Execute(null); await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Null(overlay.Model); Assert.Null(residual.Model);
        Assert.Equal(Visibility.Collapsed, ((StackPanel)overlay.Parent).Visibility);
        view.DataContext = null;
    });

    [Fact]
    public Task JointResultBindingsDisappearWhenSourceChanges() => OnDispatcher(async () =>
    {
        var model = new MainWindowViewModel(); var view = new ModalAnalysisView { DataContext = model };
        view.Measure(new Size(900, 600)); view.Arrange(new Rect(0, 0, 900, 600));
        var plot = Assert.IsType<PlotView>(view.FindName("ResultPlot"));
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
        var model = new MainWindowViewModel(); var view = new ModalAnalysisView { DataContext = model };
        view.Measure(new Size(900, 700)); view.Arrange(new Rect(0, 0, 900, 700));
        var button = Assert.IsType<Button>(view.FindName("AutoAnalyzeButton"));
        var table = Assert.IsType<DataGrid>(view.FindName("ChecksTable"));
        await model.ImportAsync(System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", "overlapping-modes.frf"), _ => null);
        model.AnalysisMethod = model.AnalysisMethods[1];
        await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.Same(model.AutoAnalysisCommand, button.Command);
        button.Command.Execute(null);
        Assert.True(model.IsBusy);
        while (model.IsBusy) await Task.Delay(20);
        await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.False(model.HasError, model.ErrorMessage); Assert.Equal(4, table.Items.Count);
        model.NewProject(); await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.Empty(table.Items); view.DataContext = null;
    });

    [Fact]
    public Task UnifiedSelectorsUpdateVisibleResultAndCommandAvailability() => OnDispatcher(async () =>
    {
        var model = new MainWindowViewModel(); var view = new ModalAnalysisView { DataContext = model };
        view.Measure(new Size(720, 600)); view.Arrange(new Rect(0, 0, 720, 600));
        var source = Assert.IsType<ComboBox>(view.FindName("SourceSelector"));
        var method = Assert.IsType<ComboBox>(view.FindName("MethodSelector"));
        var run = Assert.IsType<Button>(view.FindName("RunFitButton"));
        var options = Assert.IsType<WrapPanel>(view.FindName("JointOptions"));
        var panel = Assert.IsType<StackPanel>(view.FindName("ResultPanel"));
        var table = Assert.IsType<DataGrid>(view.FindName("ModesTable"));
        await model.ImportAsync(System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", "overlapping-modes.frf"), _ => null);
        // User input runs after the import's queued binding transfers, not in its completion callback.
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.False(model.IsBusy); Assert.Same(model.AnalysisMethod, method.SelectedItem);
        method.SelectedItem = model.AnalysisMethods[1]; model.AnalysisSeeds = "470, 530";
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); Assert.True(run.IsEnabled); Assert.Equal(Visibility.Visible, options.Visibility);
        run.Command.Execute(null); while (model.IsBusy) await Task.Delay(20);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); Assert.False(model.HasError, model.ErrorMessage);
        Assert.Equal(2, table.Items.Count); Assert.Equal(Visibility.Visible, panel.Visibility);
        source.SelectedItem = model.MultiSources[1]; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.False(run.IsEnabled); Assert.Equal(Visibility.Collapsed, panel.Visibility); Assert.Empty(table.Items);
        source.SelectedItem = model.MultiSources[0]; method.SelectedItem = model.AnalysisMethods[0];
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); Assert.Equal(Visibility.Collapsed, options.Visibility);
        Assert.Empty(table.Items); Assert.NotNull(model.MultiMode); view.DataContext = null;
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

    [Fact]
    public Task MeasurementSelectorKeepsItsBindingAcrossAddRenameSwitchAndDelete() => OnDispatcher(async () =>
    {
        var model = new MainWindowViewModel(); var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        root.Measure(new Size(940, 680)); root.Arrange(new Rect(0, 0, 940, 680)); root.UpdateLayout();
        var selector = Assert.IsType<ComboBox>(window.FindName("MeasurementSelector"));
        var delete = Assert.IsType<Button>(window.FindName("DeleteMeasurementButton")); Assert.True(delete.IsEnabled);
        var first = model.CurrentMeasurement!.Id;
        Assert.True(model.AddMeasurement()); await Dispatcher.Yield(DispatcherPriority.DataBind);
        var second = model.CurrentMeasurement!.Id; Assert.Same(model.SelectedMeasurement, selector.SelectedItem);
        model.MeasurementSetup.Name = "P2 response"; Assert.True(model.ApplyMeasurement()); await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Same(model.SelectedMeasurement, selector.SelectedItem); Assert.Equal("P2 response", ((MeasurementChoice)selector.SelectedItem).Name);
        selector.SelectedItem = model.Measurements.Single(m => m.Id == first); await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Equal(first, model.CurrentMeasurement!.Id); Assert.Equal("测量 1", model.MeasurementSetup.Name);
        selector.SelectedItem = model.Measurements.Single(m => m.Id == second); await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Equal("P2 response", model.MeasurementSetup.Name); Assert.NotNull(BindingOperations.GetBinding(selector, Selector.SelectedItemProperty));
        Assert.True(model.DeleteCurrentMeasurement(_ => true)); await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Equal(first, model.CurrentMeasurement!.Id); Assert.Same(model.SelectedMeasurement, selector.SelectedItem);
        Assert.Equal("测量 1", selector.Text); Assert.Single(selector.Items);
        Assert.True(model.DeleteCurrentMeasurement(_ => true)); await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.NotEqual(first, model.CurrentMeasurement!.Id); Assert.Same(model.SelectedMeasurement, selector.SelectedItem);
        Assert.NotEqual("", selector.SelectionBoxItem); Assert.True(delete.IsEnabled);
        window.DataContext = null; window.Close();
    });

    [Fact]
    public Task MeasurementSelectorDisplaysNameAfterOpeningDifferentProject() => OnDispatcher(async () =>
    {
        var directory = System.IO.Directory.CreateTempSubdirectory("measurement-selector-").FullName;
        var model = new MainWindowViewModel(); var window = new MainWindow(model);
        try
        {
            var root = (FrameworkElement)window.Content;
            root.Measure(new Size(940, 680)); root.Arrange(new Rect(0, 0, 940, 680)); root.UpdateLayout();
            var items = ModalTesting.TestSupport.SharedModalFixture.Create();
            var path = System.IO.Path.Combine(directory, "different-project.mtproj");
            await new ModalTesting.Storage.Projects.ProjectStore().SaveFileAsync(path, new(items, items[0].Definition.Id));
            Assert.True(await model.OpenProjectAsync(path), model.ErrorMessage);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            var selector = Assert.IsType<ComboBox>(window.FindName("MeasurementSelector"));
            Assert.Same(model.SelectedMeasurement, selector.SelectedItem);
            Assert.Equal(items[0].Definition.Name, selector.Text);
            Assert.NotEqual("", selector.SelectionBoxItem);
        }
        finally { window.DataContext = null; window.Close(); System.IO.Directory.Delete(directory, true); }
    });

    [Fact]
    public Task SharedSelectorsAndPlotsBindAfterRestoreAndClearOnInvalidation() => OnDispatcher(async () =>
    {
        var directory = System.IO.Directory.CreateTempSubdirectory("shared-wpf-").FullName;
        try
        {
            var items = ModalTesting.TestSupport.SharedModalFixture.Create();
            var path = System.IO.Path.Combine(directory, "result.mtproj");
            await new ModalTesting.Storage.Projects.ProjectStore().SaveFileAsync(path,
                new(items, items[2].Definition.Id, sharedModal: ModalTesting.TestSupport.SharedModalFixture.Exact(items)));
            var model = new MainWindowViewModel(); var view = new LocalSharedResultPanel { DataContext = model };
            view.Measure(new Size(900, 600)); view.Arrange(new Rect(0, 0, 900, 600));
            Assert.True(await model.OpenProjectAsync(path), model.ErrorMessage);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var modes = Assert.IsType<ComboBox>(view.FindName("ModeSelector"));
            var points = Assert.IsType<ComboBox>(view.FindName("PointSelector"));
            var plot = Assert.IsType<PlotView>(view.FindName("ShapePlot"));
            Assert.Same(model.SharedShapePlot, plot.Model); Assert.NotNull(plot.Model);
            modes.SelectedItem = model.SharedModes[1]; points.SelectedItem = model.SharedPoints[4];
            await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.Equal(2, model.SelectedSharedMode!.Number); Assert.Equal(items[4].Definition.Id, model.SelectedSharedPoint!.Id);
            Assert.Equal(-1, model.SharedShapeRows[3].RelativeComponent);
            model.MeasurementSetup.Name = "renamed included point"; Assert.True(model.ApplyMeasurement());
            await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.Null(plot.Model); Assert.Empty(modes.Items); Assert.Empty(points.Items);
            view.DataContext = null;
        }
        finally { System.IO.Directory.Delete(directory, true); }
    });

    [Fact]
    public Task StructureAnimationUsesLiveBindingsAndStopsAtLifecycleBoundaries() => OnDispatcher(async () =>
    {
        var directory = System.IO.Directory.CreateTempSubdirectory("structure-wpf-").FullName;
        var model = new MainWindowViewModel(); var view = new StructureView { DataContext = model };
        try
        {
            var items = ModalTesting.TestSupport.SharedModalFixture.Create();
            var path = System.IO.Path.Combine(directory, "structure.mtproj");
            var geometry = new ModalTesting.Core.Models.StructureGeometry(Enumerable.Range(0, 4).Select(i => new ModalTesting.Core.Models.StructureEdge(items[i].Definition.Id, items[i + 1].Definition.Id)));
            await new ModalTesting.Storage.Projects.ProjectStore().SaveFileAsync(path,
                new(items, items[0].Definition.Id, sharedModal: ModalTesting.TestSupport.SharedModalFixture.Exact(items), structure: geometry));
            Assert.True(await model.OpenProjectAsync(path), model.ErrorMessage);
            view.Measure(new Size(900, 700)); view.Arrange(new Rect(0, 0, 900, 700));
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var plot = Assert.IsType<PlotView>(view.FindName("GeometryPlot"));
            var button = Assert.IsType<Button>(view.FindName("PlayButton"));
            var phase = Assert.IsType<Slider>(view.FindName("PhaseSlider"));
            var modes = Assert.IsType<ComboBox>(view.FindName("StructureModeSelector"));
            Assert.Same(model.StructurePlot, plot.Model); Assert.Same(model.PlayStructureCommand, button.Command);
            model.SetStructureViewActive(true); Assert.True(button.Command.CanExecute(null));
            button.Command.Execute(null); Assert.True(model.StructurePlaying);
            var originalPlot = model.StructurePlot; model.AdvanceStructureAnimation(TimeSpan.FromSeconds(.5));
            Assert.Equal(90, model.StructurePhase, 8); Assert.Same(originalPlot, model.StructurePlot);
            await Task.Delay(120); Assert.True(model.StructurePlaying); Assert.True(model.StructurePhase > 90);
            Assert.Equal(model.StructurePhase, phase.Value, 8); Assert.False(model.IsDirty);
            phase.Value = 180; await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.False(model.StructurePlaying); Assert.Equal(180, model.StructurePhase);
            model.StartStructureAnimation(); model.SelectedTab = 7; Assert.False(model.StructurePlaying);
            model.SelectedTab = 8; Assert.False(model.StructurePlaying); model.StartStructureAnimation();
            modes.SelectedItem = model.SharedModes[1]; await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.False(model.StructurePlaying); Assert.Equal(2, model.StructureScene!.ModeNumber); Assert.Equal(0, model.StructurePhase);
            model.StartStructureAnimation(); var save = model.SaveProjectAsync(path); Assert.False(model.StructurePlaying); Assert.True(await save);
            model.StartStructureAnimation(); view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent)); Assert.False(model.StructurePlaying);
            model.SetStructureViewActive(true); model.StartStructureAnimation(); model.ClearSharedCommand.Execute(null);
            Assert.False(model.StructurePlaying); Assert.Null(model.StructureScene); Assert.NotNull(plot.Model);
            Assert.All(model.StructurePlot!.Series.OfType<OxyPlot.Series.LineSeries>(), line => Assert.Equal(OxyPlot.LineStyle.Dash, line.LineStyle));
        }
        finally { model.PauseStructureAnimation(); view.DataContext = null; System.IO.Directory.Delete(directory, true); }
    });

    [Fact]
    public Task ReportEntryAndPreviewNavigationUseBoundCurrentSource() => OnDispatcher(async () =>
    {
        var model = new MainWindowViewModel(); var view = new ExportView { DataContext = model };
        view.Measure(new Size(900, 600)); view.Arrange(new Rect(0, 0, 900, 600));
        var button = Assert.IsType<Button>(view.FindName("PreviewReportButton")); Assert.False(button.IsEnabled);
        Assert.Same(MainWindow.PreviewReportCommand, button.Command);
        await model.ImportAsync(System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", "isolated-mode-clean.frf"), _ => null);
        var prepared = await model.PrepareReportAsync(); Assert.False(model.HasError, model.ErrorMessage); Assert.NotNull(prepared);
        var window = new ReportPreviewWindow(prepared);
        var image = Assert.IsType<Image>(window.FindName("PageImage")); Assert.NotNull(image.Source);
        var first = image.Source; var next = Assert.IsType<Button>(window.FindName("Next"));
        Assert.True(next.IsEnabled); next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Assert.NotSame(first, image.Source);
        Assert.Contains("2 /", Assert.IsType<TextBlock>(window.FindName("PageNumber")).Text);
        Assert.Single(Assert.IsType<ComboBox>(window.FindName("FigureChoice")).Items);
        window.Close(); model.NewProject(); await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.False(button.IsEnabled); view.DataContext = null;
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
