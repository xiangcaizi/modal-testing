using System.Windows;
using System.IO;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Core.Models;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0)][InlineData(1)][InlineData(2)]
    public Task ViewerButtonsRecoverAfterCancelledWorkWithoutAdditionalInput(int path) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        var owner = new MainWindow(vm) { Left = -10000, Top = -10000, WindowStyle = WindowStyle.None,
            WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
        ModalComparisonWindow? viewer = null;
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(path));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            owner.Show();
            viewer = new(path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm))
            { Owner = owner, Left = -10000, Top = -10000, WindowStyle = WindowStyle.None,
                WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
            viewer.Show(); await Idle();
            var save = (Button)viewer.FindName("SaveProject"); var export = (Button)viewer.FindName("ExportCurrentResult");
            Assert.True(save.IsEnabled && export.IsEnabled);
            await File.WriteAllTextAsync(files.Path("cancel.frf"), "100 1 2\n200 3 4");
            var busyChecked = false;
            await vm.ImportAsync(files.Path("cancel.frf"), _ =>
            {
                var frame = new DispatcherFrame();
                viewer.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame);
                Assert.True(vm.IsBusy); Assert.False(save.IsEnabled); Assert.False(export.IsEnabled);
                busyChecked = true; return null;
            });
            await Idle(); Assert.True(busyChecked); Assert.False(vm.IsBusy);
            Assert.True(save.IsEnabled, "Save stayed disabled after the operation ended");
            Assert.True(export.IsEnabled, "Export stayed disabled after the operation ended");
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage); await Idle();
            Assert.True(save.IsEnabled && export.IsEnabled);
        }
        finally { viewer?.Close(); vm.NewProject(); owner.DataContext = null; owner.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); owner.UpdateLayout(); viewer?.UpdateLayout(); }
    });

    [Theory][InlineData(0, 0)][InlineData(0, 1)][InlineData(0, 2)]
    [InlineData(1, 0)][InlineData(1, 1)][InlineData(2, 0)][InlineData(2, 2)]
    public Task LinkedModalWindowCanSaveItsOwningProject(int path, int kind) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var owner = new MainWindow(vm) { Left = -10000, Top = -10000, WindowStyle = WindowStyle.None,
            WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
        ModalComparisonWindow? viewer = null;
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(path));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            if (path == 0 && kind == 1) await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 0 && kind == 2) await vm.FitRealModalAsync();
            else if (path == 1 && kind == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 2 && kind == 2) await vm.FitMatrixDynamicsAsync();
            Assert.False(vm.HasError, vm.ErrorMessage);
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(path == 0 ? vm.PrepareCurrentDynamicsExport() : vm.PrepareCommonExport());
            Assert.True(await vm.ExportResultsAsync(files.Path("before.csv")), vm.ErrorMessage);
            vm.SelectedTab = path == 0 ? 2 : 7; vm.CommonWorkflowStep = 2;
            owner.Show();
            viewer = new(path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm))
            { Owner = owner, Left = -10000, Top = -10000, WindowStyle = WindowStyle.None,
                WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
            viewer.Show(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.True(ApplicationCommands.Save.CanExecute(null, owner));
            Assert.True(ApplicationCommands.Save.CanExecute(null, viewer), "Save cannot route from the linked viewer to its owning project");
            Assert.True(ApplicationCommands.SaveAs.CanExecute(null, viewer));
            var selector = (ComboBox)viewer.FindName("SelectedMode");
            Assert.True(ApplicationCommands.Save.CanExecute(null, selector));
            vm.SelectedCurve = vm.Curves.Single(c => c.Kind == CurveKind.Phase); Assert.True(vm.IsDirty);
            var busyObserved = false; var actionsBlocked = false;
            void DuringSave(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
            {
                if (e.PropertyName != nameof(vm.IsBusy) || !vm.IsBusy) return;
                busyObserved = true;
                actionsBlocked = !ApplicationCommands.Save.CanExecute(null, viewer) && !ApplicationCommands.SaveAs.CanExecute(null, viewer)
                    && !ModalComparisonWindow.ExportCurrentCommand.CanExecute(null, viewer);
            }
            vm.PropertyChanged += DuringSave;
            try
            {
                ApplicationCommands.Save.Execute(null, selector);
                while (vm.IsBusy) await Task.Delay(10);
                await Idle();
            }
            finally { vm.PropertyChanged -= DuringSave; }
            Assert.True(busyObserved && actionsBlocked); Assert.False(vm.IsDirty); Assert.False(vm.HasError, vm.ErrorMessage);
            var saved = await new ProjectStore().ReadFileAsync(files.Path("saved.mtproj"));
            Assert.Equal(CurveKind.Phase, Assert.IsType<FrfViewState>(saved.SelectedMeasurement.Data.View).Curve);
            Assert.Equal(vm.ProjectState, ((TextBlock)viewer.FindName("ProjectState")).Text);
            vm.SelectedCurve = vm.Curves.Single(c => c.Kind == CurveKind.Real);
            using (var locked = File.Open(files.Path("saved.mtproj"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                ApplicationCommands.Save.Execute(null, viewer); while (vm.IsBusy) await Task.Delay(10); await Idle();
                Assert.True(vm.IsDirty); Assert.Contains("无法保存工程", viewer.SaveError);
                Assert.Equal(Visibility.Visible, ((TextBlock)viewer.FindName("SaveFailure")).Visibility);
            }
            saved = await new ProjectStore().ReadFileAsync(files.Path("saved.mtproj"));
            Assert.Equal(CurveKind.Phase, Assert.IsType<FrfViewState>(saved.SelectedMeasurement.Data.View).Curve);
            ApplicationCommands.Save.Execute(null, viewer); while (vm.IsBusy) await Task.Delay(10); await Idle();
            Assert.False(vm.IsDirty); Assert.False(vm.HasError, vm.ErrorMessage); Assert.Empty(viewer.SaveError);
            Assert.Equal(Visibility.Collapsed, ((TextBlock)viewer.FindName("SaveFailure")).Visibility);
            viewer.Model.Presentation = "虚部"; viewer.Model.SelectedMode = viewer.Model.Modes.Last();
            var key = viewer.Model.SelectedModeKey;
            viewer.Model.Cards[0].Primary.Axes[0].Zoom(26, 31); viewer.Model.Cards[0].Primary.InvalidatePlot(false); await Idle();
            Assert.True(ModalComparisonWindow.ExportCurrentCommand.CanExecute(null, viewer));
            ModalComparisonWindow.ExportCurrentCommand.Execute(null, viewer); await Idle();
            Assert.False(viewer.IsVisible); Assert.Equal(6, vm.SelectedTab);
            Assert.Equal(path == 0 ? ExportSource.AdvancedModes : path == 1 ? ExportSource.AdvancedSharedModes : ExportSource.PolyreferenceModes, vm.SelectedExportSource!.Kind);
            Assert.Equal(path == 0 ? ExportContent.DynamicsParameters : ExportContent.CommonParameters, vm.SelectedExportContentKind);
            Assert.Equal(((SingleModalResultKind)kind).ToString(), viewer.Model.SelectedResultKey);
            Assert.True(await vm.ExportResultsAsync(files.Path("after.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            Assert.Same(viewer, owner.OwnedWindows.OfType<ModalComparisonWindow>().Single());
            viewer.ShowForReview(); await Idle(); Assert.True(viewer.IsVisible);
            Assert.Equal("虚部", viewer.Model.Presentation); Assert.Equal(key, viewer.Model.SelectedModeKey); Assert.True(selector.SelectedIndex >= 0);
            Assert.Equal(26, viewer.Model.Cards[0].Primary.Axes[0].ActualMinimum, 8); Assert.Equal(31, viewer.Model.Cards[0].Primary.Axes[0].ActualMaximum, 8);
            viewer.WindowState = WindowState.Minimized; viewer.ShowForReview(); await Idle(); Assert.Equal(WindowState.Normal, viewer.WindowState);
            ModalComparisonWindow.ExportCurrentCommand.Execute(null, viewer); await Idle();
            if (kind > 0)
            {
                if (path != 0) vm.ClearCommonRefinementCommand.Execute(null);
                else if (kind == 1) vm.ClearSingleRefinementCommand.Execute(null);
                else vm.ClearRealModalCommand.Execute(null);
            }
            viewer.ShowForReview(); await Idle(); Assert.Equal("Original", viewer.Model.SelectedResultKey); Assert.True(selector.SelectedIndex >= 0);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage); await Idle();
            Assert.Equal(((SingleModalResultKind)kind).ToString(), viewer.Model.SelectedResultKey); Assert.Equal("虚部", viewer.Model.Presentation);
            vm.NewProject(); await Idle(); Assert.False(ModalComparisonWindow.ExportCurrentCommand.CanExecute(null, viewer)); Assert.Empty(viewer.Model.Cards);
            Assert.Contains(viewer.InputBindings.OfType<KeyBinding>(), k => k.Key == Key.Escape && k.Command == ApplicationCommands.Close);
            var closed = false; viewer.Closed += (_, _) => closed = true;
            ApplicationCommands.Close.Execute(null, viewer); await Idle(); Assert.True(closed); Assert.True(owner.IsLoaded);
            Assert.Equal(0, hardware.OpenCalls);
        }
        finally { viewer?.Close(); vm.NewProject(); owner.DataContext = null; owner.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); owner.UpdateLayout(); viewer?.UpdateLayout(); }
    });

    [Fact]
    public Task ViewerProjectCommandsRespectOwnerPoliciesAndCloseReleasesTheModel() => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(0));
        Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
        var owner = new Window { Left = -10000, Top = -10000, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false };
        var viewer = new ModalComparisonWindow(new SingleComparisonModel(vm))
        { Left = -10000, Top = -10000, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false };
        var allowed = false; var calls = new List<(ICommand Command, object Parameter)>();
        foreach (var command in new[] { ApplicationCommands.Save, ApplicationCommands.SaveAs })
            owner.CommandBindings.Add(new(command, (_, e) => calls.Add((e.Command, e.Parameter)), (_, e) => e.CanExecute = allowed));
        try
        {
            viewer.Show(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.False(ApplicationCommands.Save.CanExecute(null, viewer)); Assert.False(ModalComparisonWindow.ExportCurrentCommand.CanExecute(null, viewer));
            owner.Show(); viewer.Owner = owner;
            Assert.False(ApplicationCommands.Save.CanExecute(null, viewer)); ApplicationCommands.Save.Execute(null, viewer); Assert.Empty(calls);
            allowed = true; var parameter = new object();
            ApplicationCommands.SaveAs.Execute(parameter, viewer); ApplicationCommands.Save.Execute(parameter, viewer);
            Assert.Equal(new[] { ApplicationCommands.SaveAs, ApplicationCommands.Save }, calls.Select(c => c.Command));
            Assert.All(calls, c => Assert.Same(parameter, c.Parameter));
            var cards = viewer.Model.Cards;
            viewer.Hide(); owner.Close();
            Assert.Null(viewer.DataContext);
            vm.NewProject(); Assert.Same(cards, viewer.Model.Cards);
        }
        finally { viewer.Close(); owner.Close(); vm.DisposeSignals(); }
    });
}
