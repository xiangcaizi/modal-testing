using ModalTesting.Core.Signals;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private SignalCalibrationDraft[] signalCalibrations = [];
    public SignalCalibrationDraft? SignalCalibration => signalCalibrations.Length == 2 ? signalCalibrations[signalChannel] : null;
    private void RestoreSignalCalibrations(SignalCalibrationSet? settings)
    {
        foreach (var draft in signalCalibrations) draft.Edited -= SignalCalibrationEdited;
        var set = settings ?? SignalCalibrationSet.Voltage;
        signalCalibrations = [new(set.Channel1, () => !IsBusy), new(set.Channel2, () => !IsBusy)];
        foreach (var draft in signalCalibrations) draft.Edited += SignalCalibrationEdited;
        Changed(nameof(SignalCalibration));
    }
    private void SignalCalibrationEdited(object? sender, EventArgs e)
    { Changed(nameof(SignalCalibrationOrigin)); InvalidateSignalResult(); }
    private SignalCalibrationSet SnapshotSignalCalibrations()
    {
        var values = new Core.Signals.SignalCalibration[2];
        for (var i = 0; i < 2; i++)
        {
            try { values[i] = signalCalibrations[i].Snapshot(); }
            catch (ArgumentException e) { throw new ArgumentException($"通道 {i + 1}：{e.Message}", e); }
        }
        return new(values[0], values[1]);
    }
}
