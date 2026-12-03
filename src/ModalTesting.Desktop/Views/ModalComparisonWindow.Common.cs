using System.Windows;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;

public partial class ModalComparisonWindow
{
    internal static void ShowCommon(FrameworkElement source, MainWindowViewModel model)
    {
        if (Window.GetWindow(source) is not { } owner) return;
        var existing = owner.OwnedWindows.OfType<ModalComparisonWindow>()
            .FirstOrDefault(w => w.Model is CommonComparisonModel && ReferenceEquals(w.Model.Source, model));
        if (existing is not null) { existing.ShowForReview(); return; }
        new ModalComparisonWindow(new CommonComparisonModel(model)) { Owner = owner, ShowActivated = owner.ShowActivated, ShowInTaskbar = owner.ShowInTaskbar }.Show();
    }
}
