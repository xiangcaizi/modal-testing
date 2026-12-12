using System.IO;
using System.Globalization;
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
    private static async Task ValidateModalViewRange(MainWindowViewModel vm, Window owner, int path, string output, List<string> images)
    {
        var prefix = path == 0 ? "single" : path == 1 ? "shared" : "matrix";
        var file = Path.Combine(output, prefix + "-view-range.mtproj");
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
            var apply = (Button)viewer.FindName("ApplyViewRange"); var locate = (Button)viewer.FindName("LocateMode");
            var error = (TextBlock)viewer.FindName("ViewRangeError");
            minimum.Text = "26.5"; maximum.Text = "27.5"; await Invoke(apply);
            Check(26.5, 27.5);
            ((ComboBox)viewer.FindName("SelectedMode")).SelectedItem = viewer.Model.Modes.Last(); await Idle();
            Require(viewer.Model.SelectedMode!.FrequencyHz > 27.5, "Fixture mode must start outside the viewport");
            await Shot("before-locate", 720, 540);
            await Invoke(locate); var frequency = viewer.Model.SelectedMode!.FrequencyHz;
            Check(frequency - .5, frequency + .5); await Shot("located", 720, 540);
            minimum.Text = "bad"; await Idle();
            Require(!apply.IsEnabled && error.IsVisible && error.Text.Contains("起始频率"), "Invalid range did not show inline feedback");
            CheckFields(true, false);
            await Shot("invalid", 720, 540);
            minimum.Text = "31"; maximum.Text = "26"; await Idle(); CheckFields(true, true);
            Require(!apply.IsEnabled, "Reversed range enabled apply"); await Shot("reversed", 720, 540);
            minimum.Text = "26"; maximum.Text = "1000000"; await Idle(); CheckFields(false, true);
            Require(!apply.IsEnabled, "Out-of-band range enabled apply"); await Shot("upper-outside", 1280, 900);
            minimum.Text = "26.1234567890123"; maximum.Text = "31.1234567890123"; await Idle();
            CheckFields(false, false);
            var enter = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(viewer), 0, Key.Enter)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            maximum.RaiseEvent(enter); await Idle(); Require(enter.Handled, "Enter was not handled by the range editor");
            Check(26.1234567890123, 31.1234567890123); Require(!error.IsVisible, "Corrected input left an error behind");
            viewer.Model.Cards[0].Primary.Axes[0].Zoom(27, 30); await Idle();
            Require(minimum.Text == "27" && maximum.Text == "30", "Mouse zoom was not reflected in the visible fields");
            await Shot("wide", 1280, 900);
            Require(!vm.IsDirty, "Viewing a frequency range changed the saved project");
            viewer.Hide(); viewer.ShowForReview(); await Idle(); Check(27, 30);
            vm.NewProject(); await Idle();
            CheckFields(false, false);
            Require(!minimum.IsEnabled && !maximum.IsEnabled && !apply.IsEnabled && !locate.IsEnabled && !error.IsVisible,
                "Empty result kept frequency controls active");

            void CheckFields(bool lowerError, bool upperError)
            {
                foreach (var (field, expected) in new[] { (minimum, lowerError), (maximum, upperError) })
                {
                    Require(Validation.GetHasError(field) == expected, "Incorrect field error ownership");
                    if (expected)
                    {
                        var message = (string)Validation.GetErrors(field)[0].ErrorContent;
                        Require(Equals(field.ToolTip, message) && System.Windows.Automation.AutomationProperties.GetHelpText(field) == message, "Field tooltip/accessibility error missing");
                        Require(field.BorderBrush.ToString() == ((System.Windows.Media.Brush)viewer.FindResource("ErrorInkBrush")).ToString(), "Field error outline missing");
                    }
                    else Require(System.Windows.Automation.AutomationProperties.GetHelpText(field).Length == 0, "Corrected field retains stale help");
                }
            }

            void Check(double low, double high)
            {
                foreach (var card in viewer.Model.Cards)
                    foreach (var plot in card.Phase is null ? new[] { card.Primary } : new[] { card.Primary, card.Phase })
                        Require(Math.Abs(plot.Axes[0].ActualMinimum - low) < 1e-10 && Math.Abs(plot.Axes[0].ActualMaximum - high) < 1e-10,
                            "Viewer frequency range is inconsistent across charts");
                Require(double.Parse(minimum.Text, CultureInfo.InvariantCulture) == low && double.Parse(maximum.Text, CultureInfo.InvariantCulture) == high,
                    "Frequency field precision was lost");
            }
            async Task Shot(string suffix, int width, int height)
            {
                var shot = Path.Combine(output, prefix + "-view-range-" + suffix + ".png");
                await RenderVersionWindow(viewer, shot, width, height); images.Add(shot);
                foreach (var control in new FrameworkElement[] { minimum, maximum, apply, locate })
                {
                    var origin = control.TranslatePoint(new Point(), viewer);
                    Require(origin.X >= 0 && origin.Y >= 0 && origin.X + control.ActualWidth <= viewer.ActualWidth
                        && origin.Y + control.ActualHeight <= viewer.ActualHeight, "Range controls are clipped");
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
