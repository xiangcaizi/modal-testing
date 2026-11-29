using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateModalViewerScroll(MainWindowViewModel vm, Window owner, int path, string output, List<string> images)
    {
        var prefix = path == 0 ? "single" : path == 1 ? "shared" : "matrix";
        var file = Path.Combine(output, prefix + "-viewer-scroll.mtproj");
        await new ProjectStore().SaveFileAsync(file, ModalPlotFixture.Create(path, longLabels: true));
        Require(await vm.OpenProjectAsync(file), vm.ErrorMessage);
        if (path == 0) await vm.FitRealModalAsync();
        else if (path == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
        else await vm.FitMatrixDynamicsAsync();
        Require(!vm.HasError, vm.ErrorMessage); Require(await vm.SaveProjectAsync(file), vm.ErrorMessage);
        var viewer = new ModalComparisonWindow(path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm))
            { Owner = owner, Width = 720, Height = 540 };
        PrepareOffscreen(viewer); viewer.Show();
        try
        {
            await Idle();
            var viewport = (ScrollViewer)viewer.FindName("PlotViewport"); var cards = (ItemsControl)viewer.FindName("PlotCards");
            var forms = Descendants(viewer).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "联动曲线形式");
            var results = Descendants(viewer).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "联动窗口当前结果");
            var index = Math.Min(1, viewer.Model.Cards.Count - 1);
            var card = (FrameworkElement)cards.ItemContainerGenerator.ContainerFromIndex(index);
            viewport.ScrollToVerticalOffset(card.TranslatePoint(new Point(), cards).Y + 25); await Idle();
            var fraction = -card.TranslatePoint(new Point(), viewport).Y / card.ActualHeight;
            Require(fraction > 0, "Fixture did not scroll into a card");
            await Shot("narrow", 720, 540); Check();
            await Shot("wide", 1280, 540); Check();
            forms.SelectedItem = "相位"; await Idle(); Check();
            var kind = results.SelectedValue; results.SelectedValue = "Original"; await Idle(); Check();
            results.SelectedValue = kind; await Idle(); Check();
            await Shot("returned", 720, 540); Check();
            viewer.Hide(); viewer.ShowForReview(); await Idle(); Check();
            var another = Path.Combine(output, prefix + "-viewer-scroll-next.mtproj");
            await new ProjectStore().SaveFileAsync(another, ModalPlotFixture.Create(path, longLabels: true));
            Require(await vm.OpenProjectAsync(another), vm.ErrorMessage); await Idle();
            Require(viewport.VerticalOffset == 0, "Another input retained the old scroll offset");
            Require(results.SelectedIndex >= 0 && results.SelectedItem is ModalPlotChoice choice && choice.Key == viewer.Model.SelectedResultKey,
                "The result selector is blank or differs from the displayed result");
            await Shot("new-input", 720, 540);

            void Check()
            {
                var target = (FrameworkElement)cards.ItemContainerGenerator.ContainerFromIndex(index);
                var offset = target.TranslatePoint(new Point(), cards).Y + fraction * target.ActualHeight;
                Require(Math.Abs(viewport.VerticalOffset - Math.Clamp(offset, 0, viewport.ScrollableHeight)) < 1,
                    "Viewer lost the channel's relative position after reflow");
            }
            async Task Shot(string suffix, int width, int height)
            {
                var shot = Path.Combine(output, prefix + "-viewer-scroll-" + suffix + ".png");
                await RenderVersionWindow(viewer, shot, width, height); images.Add(shot);
            }
        }
        finally { viewer.Close(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); viewer.UpdateLayout(); }
    }
}
