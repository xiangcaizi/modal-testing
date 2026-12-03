using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData("", "80", "1", "3", true)]
    [InlineData("NaN", "80", "1", "3", true)]
    [InlineData("40", "Infinity", "1", "3", true)]
    [InlineData("40", "1e200", "1", "3", true)]
    [InlineData("0", "80", "1", "3", true)]
    [InlineData("90", "80", "1", "3", true)]
    [InlineData("40", "80", "1", "100", true)]
    [InlineData("40", "80", "4", "3", true)]
    [InlineData("40", "80", "1,5", "3", true)]
    [InlineData("1e16", "10000000000000002", "1", "3", true)]
    [InlineData("40", "40", "3", "3", false)]
    [InlineData("4e1", "8e1", "1", "3", false)]
    public void BoundFieldErrorsFollowDomainRulesWithoutChangingText(string minimum, string maximum, string lowDamping, string highDamping, bool invalid)
    {
        var row = new RealModalBoundRow(4, new("mode", 40, 80, .01, .03), () => { })
        { MinimumHz = minimum, MaximumHz = maximum, MinimumDampingPercent = lowDamping, MaximumDampingPercent = highDamping };
        var errors = Assert.IsAssignableFrom<System.ComponentModel.INotifyDataErrorInfo>(row);
        Assert.Equal(invalid, errors.HasErrors);
        if (invalid) Assert.Throws<ArgumentException>(() => row.Read()); else row.Read();
        Assert.Equal(new[] { minimum, maximum, lowDamping, highDamping }, new[] { row.MinimumHz, row.MaximumHz, row.MinimumDampingPercent, row.MaximumDampingPercent });
        Assert.All(new[] { "MinimumHz", "MaximumHz", "MinimumDampingPercent", "MaximumDampingPercent" }.SelectMany(p => errors.GetErrors(p).Cast<string>()), error => Assert.Contains("第 4 阶", error));
    }

    [Theory][InlineData(0, false)][InlineData(0, true)][InlineData(1, false)][InlineData(1, true)][InlineData(2, true)]
    public Task BoundFieldsIdentifyErrorsAndRecoverAcrossRefinementKinds(int path, bool real) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        var host = new ContentControl();
        var window = new Window { Content = host, Width = 430, Height = 430, Left = -10000, Top = -10000, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), path == 0 ? ModalFocusFixture.Single() : ModalFocusFixture.Common(path == 2));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            UserControl panel = path == 0 ? real ? new RealModalPanel() : new ComplexModalSettingsPanel() : new CommonSearchPanel();
            panel.DataContext = path == 0 ? vm : path == 2 ? vm.MatrixSearch : real ? vm.SharedRealSearch : vm.SharedSearch;
            host.Content = panel; window.Show(); await Idle();
            var editor = RefinementVisuals(panel).OfType<ModalBoundsEditor>().Single();
            var grid = (DataGrid)editor.FindName("BoundsTable");
            var row = editor.Rows![0];
            var maximum = Box(nameof(RealModalBoundRow.MaximumDampingPercent));
            var minimum = Box(nameof(RealModalBoundRow.MinimumDampingPercent));
            var before = row.MaximumDampingPercent;
            Edit(maximum, "100"); await Idle();
            Assert.True(Validation.GetHasError(maximum), "Invalid damping must mark its actual input field.");
            Assert.False(Validation.GetHasError(minimum));
            Assert.Contains("第 1 阶", Validation.GetErrors(maximum)[0].ErrorContent.ToString());
            Assert.Contains("100%", Validation.GetErrors(maximum)[0].ErrorContent.ToString());
            Assert.False((path == 0 ? real ? vm.FitRealModalCommand : vm.FitComplexModalCommand : path == 2 ? vm.FitMatrixDynamicsCommand : real ? vm.RefineSharedRealCommand : vm.RefineSharedEqualCommand).CanExecute(null));
            Edit(maximum, before); await Idle(); Assert.False(Validation.GetHasError(maximum));
            var low = Box(nameof(RealModalBoundRow.MinimumHz)); var high = Box(nameof(RealModalBoundRow.MaximumHz));
            var highBefore = row.MaximumHz;
            Edit(low, highBefore); Edit(high, "1"); await Idle();
            Assert.True(Validation.GetHasError(low)); Assert.True(Validation.GetHasError(high));
            Edit(high, highBefore); await Idle();
            Assert.False(Validation.GetHasError(low)); Assert.False(Validation.GetHasError(high));
            Assert.Equal(row.Read().MinimumFrequencyHz, row.Read().MaximumFrequencyHz); // Equal bounds remain valid fixed parameters.
            Assert.Equal(1, grid.FrozenColumnCount);
            Assert.True(grid.Columns[0].ActualWidth >= 56, "The mode column must not shrink until its number is clipped.");
            Assert.False(grid.CanUserReorderColumns);
            TextBox Box(string property) => RefinementVisuals(grid).OfType<TextBox>().Single(t => ReferenceEquals(t.DataContext, row) && BindingOperations.GetBinding(t, TextBox.TextProperty)?.Path.Path == property);
        }
        finally { host.DataContext = null; window.Close(); vm.DisposeSignals(); }
        static void Edit(TextBox box, string text) { box.SetCurrentValue(TextBox.TextProperty, text); box.GetBindingExpression(TextBox.TextProperty)!.UpdateSource(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });
}
