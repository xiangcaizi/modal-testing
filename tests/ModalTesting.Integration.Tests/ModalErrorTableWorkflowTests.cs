using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(1)][InlineData(2)]
    public Task ErrorTableCopyUsesFullPrecisionAndFollowsViewedChannel(int path) => OnDispatcher(async () =>
    {
        using var files = new Files();
        var vm = new MainWindowViewModel(new NoHardware());
        var panel = new CommonCurrentPanel();
        var window = new Window { DataContext = vm, Content = panel, Width = 960, Height = 700,
            Left = -10000, Top = -10000, WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(path));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            window.Show(); ((TabControl)panel.FindName("ResultTabs")).SelectedIndex = 1; await Idle();
            var grid = (DataGrid)panel.FindName("Errors");
            var channel = vm.CommonChannels.First(c => c.ErrorPercent is > 0);
            var copiedValue = grid.Columns[3].OnCopyingCellClipboardContent(channel)?.ToString();
            Assert.Equal(channel.ErrorPercent!.Value.ToString("R", CultureInfo.InvariantCulture), copiedValue);
            Assert.Equal(DataGridSelectionUnit.Cell, grid.SelectionUnit);
            grid.SelectedCells.Clear();
            grid.SelectedCells.Add(new(channel, grid.Columns[0]));
            grid.SelectedCells.Add(new(channel, grid.Columns[3]));
            grid.CurrentCell = new(channel, grid.Columns[3]); await Idle();
            Assert.Equal(channel.Definition.Id, vm.CommonChannelId);
            Assert.True(ApplicationCommands.Copy.CanExecute(null, grid));
            Assert.Contains(copiedValue!, ResultTableCopy.SelectedText(grid));
            var copy = ResultTableCopy.SelectedText(grid);
            vm.CommonChannel = vm.CommonChannels.Last(); await Idle();
            Assert.Equal(vm.CommonChannel, grid.CurrentCell.Item);
            Assert.Equal(copy, ResultTableCopy.SelectedText(grid));
            var before = vm.CommonCurrent;
            vm.SelectedTab = 6; vm.SelectedTab = 7; await Idle();
            Assert.Same(before, vm.CommonCurrent);
            Assert.Equal(vm.CommonChannel, grid.CurrentCell.Item);
        }
        finally { window.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });
}
