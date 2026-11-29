using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.Views;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task FollowingModeDoesNotMoveTheSurroundingResultsPage() => OnDispatcher(async () =>
    {
        var table = new DataGrid { AutoGenerateColumns = true, IsReadOnly = true, CanUserAddRows = false, Height = 200, MaxHeight = 200,
            ItemsSource = Enumerable.Range(1, 24).Select(i => new CommonModalParameter(i, $"mode-{i}", i * 10, .02)).ToArray() };
        ResultTableFocus.Enable(table);
        var layout = new StackPanel(); layout.Children.Add(new Border { Height = 400 }); layout.Children.Add(table);
        layout.Children.Add(new Border { Height = 500 });
        var scroll = new ScrollViewer { Content = layout };
        var window = new Window { Content = scroll, Width = 600, Height = 300, Left = -10000, Top = -10000,
            WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            window.Show(); await Idle();
            scroll.ScrollToVerticalOffset(600); await Idle();
            var offset = scroll.VerticalOffset;
            ResultTableFocus.Follow(table, table.Items[^1]); await Idle();
            Assert.Equal(offset, scroll.VerticalOffset);
            Assert.NotNull(table.ItemContainerGenerator.ContainerFromItem(table.CurrentCell.Item));
            Assert.False(table.IsKeyboardFocusWithin);
            window.Height = 150; await Idle();
            Assert.InRange(table.MaxHeight, 100, scroll.ViewportHeight);
            Assert.Equal(offset, scroll.VerticalOffset);
            window.Height = 300; await Idle(); Assert.Equal(200, table.MaxHeight);
            table.BringIntoView(); await Idle(); Assert.NotEqual(offset, scroll.VerticalOffset);
        }
        finally { window.Close(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });

    [Fact]
    public Task ViewedModeIsVisibleWithoutChangingCopySelectionOrKeyboardFocus() => OnDispatcher(async () =>
    {
        var rows = Enumerable.Range(1, 24).Select(i => new CommonModalParameter(i, $"mode-{i}", i * 10, .02)).ToArray();
        var table = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false,
            RowHeight = 36, SelectionUnit = DataGridSelectionUnit.Cell, SelectionMode = DataGridSelectionMode.Extended };
        table.Columns.Add(new DataGridTextColumn { Header = "阶次", Binding = new Binding("Number"), Width = 90 });
        table.Columns.Add(new DataGridTextColumn { Header = "频率", Binding = new Binding("FrequencyHz"), Width = 120 });
        table.ItemsSource = rows;
        ResultTableFocus.Enable(table);
        var button = new Button { Content = "查看曲线", Height = 36 };
        var layout = new DockPanel(); DockPanel.SetDock(button, Dock.Top); layout.Children.Add(button); layout.Children.Add(table);
        var window = new Window { Content = layout, Width = 500, Height = 260, Left = -10000, Top = -10000,
            WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            window.Show(); await Idle();
            table.CurrentCell = new(table.Items[0], table.Columns[1]);
            table.SelectedCells.Add(table.CurrentCell);
            var copied = ResultTableCopy.SelectedText(table);
            ResultTableFocus.Follow(table, rows[^1]); await Idle();
            Assert.False(table.IsKeyboardFocusWithin);
            Assert.Equal(copied, ResultTableCopy.SelectedText(table));
            CheckVisible(rows[^1]);
            table.Items.SortDescriptions.Add(new SortDescription("FrequencyHz", ListSortDirection.Descending)); await Idle();
            table.SelectedCells.Add(new(rows[0], table.Columns[1]));
            ResultTableFocus.Follow(table, rows[1]); await Idle(); CheckVisible(rows[1]);
            Assert.Equal(copied, ResultTableCopy.SelectedText(table));
            layout.Children.Remove(table); await Idle();
            ResultTableFocus.Follow(table, rows[12]);
            layout.Children.Add(table); await Idle(); CheckVisible(rows[12]);
            ResultTableFocus.Follow(table, rows[3]); ResultTableFocus.Follow(table, rows[20]);
            await Idle(); CheckVisible(rows[20]);
            ResultTableFocus.Follow(table, null); await Idle(); Assert.False(table.CurrentCell.IsValid);
        }
        finally { window.Close(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        void CheckVisible(object row)
        {
            Assert.Equal(row, table.CurrentCell.Item);
            var container = Assert.IsType<DataGridRow>(table.ItemContainerGenerator.ContainerFromItem(row));
            var viewport = ViewerChildren(table).OfType<ScrollContentPresenter>().First();
            var top = container.TranslatePoint(new Point(), viewport).Y;
            Assert.True(top >= -.5 && top + container.ActualHeight <= viewport.ActualHeight + .5,
                $"Viewed row is outside the table viewport: top={top}, height={container.ActualHeight}, viewport={viewport.ActualHeight}");
        }
    });
}
