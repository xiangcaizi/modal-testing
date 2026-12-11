using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0)][InlineData(1)]
    public Task TransferResponseSelectorTracksRepublishedAndRestoredResults(int initial) => OnDispatcher(async () =>
    {
        var vm = new MainWindowViewModel(new NoHardware()); var first = SignalTransferFixture.Spectrum();
        var second = new SignalTransferSpectrum(first.Source with { ResponseChannel = 1 }, first.Bins.Select(b => b.Density));
        var editor = new SignalTransferEditorModel(vm, first.Source.Header, first.Source.Options);
        editor.Publish([first, second], 90, 150); editor.ResultIndex = initial; editor.TabIndex = 2;
        var view = new SignalTransferView(editor); var window = TransferTestWindow(view);
        try
        {
            window.Show(); await TransferIdle(window);
            var selector = (ComboBox)view.FindName("ResultSelector"); Check(initial);
            for (var round = 0; round < 3; round++)
            {
                selector.SetCurrentValue(Selector.SelectedIndexProperty, 1); await TransferIdle(window); Check(1);
                editor.Publish([first, second], 90, 150); await TransferIdle(window); Check(0);
            }
            selector.SetCurrentValue(Selector.SelectedIndexProperty, 1); await TransferIdle(window);
            var restored = SignalTransferEditorModel.RestoreDraft(vm, editor.CaptureDraft(first.Source.Footer.SampleCount));
            view.DataContext = restored; await TransferIdle(window); editor = restored; Check(1);
            editor.Responses[1].Included = false; await TransferIdle(window);
            Assert.Empty(selector.Items); Assert.Equal(-1, selector.SelectedIndex); Assert.Null(editor.SelectedResult);
            editor.Publish([first], 90, 150); await TransferIdle(window); Check(0);
            void Check(int index)
            {
                Assert.Equal(index, editor.ResultIndex); Assert.Equal(index, selector.SelectedIndex);
                Assert.Equal(index, Assert.IsType<SignalChannelChoice>(selector.SelectedItem).Index);
                Assert.Same(editor.Results[index], editor.SelectedResult);
                Assert.NotNull(BindingOperations.GetBinding(selector, Selector.SelectedValueProperty));
            }
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
    });
}
