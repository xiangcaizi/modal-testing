using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateModalViewHistory(MainWindowViewModel vm, Window owner, int path, string output, List<string> images)
    {
        var prefix = path == 0 ? "single" : path == 1 ? "shared" : "matrix";
        var file = Path.Combine(output, prefix + "-view-history.mtproj");
        await new ProjectStore().SaveFileAsync(file, ModalPlotFixture.Create(path));
        Require(await vm.OpenProjectAsync(file), vm.ErrorMessage);
        if (path == 0) await vm.FitRealModalAsync();
        else if (path == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
        else await vm.FitMatrixDynamicsAsync();
        Require(!vm.HasError, vm.ErrorMessage); Require(await vm.SaveProjectAsync(file), vm.ErrorMessage);
        var viewer = new ModalComparisonWindow(path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm)) { Owner = owner };
        PrepareOffscreen(viewer); viewer.Show();
        try
        {
            var minimum = (TextBox)viewer.FindName("ViewMinimum"); var maximum = (TextBox)viewer.FindName("ViewMaximum");
            var apply = (Button)viewer.FindName("ApplyViewRange"); var back = (Button)viewer.FindName("PreviousView");
            var locate = (Button)viewer.FindName("LocateMode");
            await Idle(); Require(!back.IsEnabled, "Initial viewer has unexpected history");
            minimum.Text = "26.5"; maximum.Text = "27.5"; await Invoke(apply);
            ((ComboBox)viewer.FindName("SelectedMode")).SelectedItem = viewer.Model.Modes.Last(); await Idle();
            await Invoke(locate); Require(back.IsEnabled, "Locate did not create a return point");
            await Shot("located", 720, 540);
            minimum.Text = "bad"; await Idle(); await Invoke(back); Check(26.5, 27.5);
            Require(((TextBlock)viewer.FindName("ViewRangeError")).Visibility == Visibility.Collapsed, "Returning retained a stale draft error");
            await Shot("returned", 720, 540);
            viewer.Hide(); viewer.ShowForReview(); await Idle(); Require(back.IsEnabled, "History was lost when hiding the viewer");
            var shortcut = viewer.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.Left && k.Modifiers == ModifierKeys.Alt);
            Require(ReferenceEquals(shortcut.Command, viewer.Model.PreviousViewCommand), "Back shortcut not bound to shared history");
            shortcut.Command.Execute(null); await Idle(); Check(15, 60); Require(!back.IsEnabled, "Empty history stayed active");
            viewer.Model.Cards[0].Primary.Axes[0].Zoom(25, 40);
            viewer.Model.Cards[0].Primary.Axes[0].Zoom(26, 39);
            viewer.Model.Cards[^1].Phase!.Axes[0].Zoom(27, 38); await Idle();
            await Invoke(back); Check(15, 60); Require(!back.IsEnabled, "Continuous zoom required multiple returns");
            await Shot("full", 1280, 900);
            Require(!vm.IsDirty, "Viewing history modified the project");
            minimum.Text = "26"; maximum.Text = "31"; await Invoke(apply);
            vm.NewProject(); await Idle(); Require(!back.IsEnabled, "Old project history remained accessible");

            void Check(double low, double high)
            {
                foreach (var card in viewer.Model.Cards)
                    foreach (var plot in new[] { card.Primary, card.Phase! })
                        Require(plot.Axes[0].ActualMinimum == low && plot.Axes[0].ActualMaximum == high, "History did not restore every frequency axis");
            }
            async Task Shot(string suffix, int width, int height)
            {
                var shot = Path.Combine(output, prefix + "-view-history-" + suffix + ".png");
                await RenderVersionWindow(viewer, shot, width, height); images.Add(shot);
                foreach (var control in new FrameworkElement[] { minimum, maximum, apply, back, locate })
                {
                    var origin = control.TranslatePoint(new Point(), viewer);
                    Require(origin.X >= 0 && origin.Y >= 0 && origin.X + control.ActualWidth <= viewer.ActualWidth
                        && origin.Y + control.ActualHeight <= viewer.ActualHeight, "History controls are clipped");
                }
            }
        }
        finally { viewer.Close(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); viewer.UpdateLayout(); }
        async Task Invoke(Button button)
        {
            ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke(); await Idle();
        }
    }
}
