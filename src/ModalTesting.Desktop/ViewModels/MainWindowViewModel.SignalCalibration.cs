using ModalTesting.Core.Signals;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private SignalCalibrationDraft[] signalCalibrations = [];
    public SignalCalibrationDraft? SignalCalibration => signalChannel >= 0 && signalChannel < signalCalibrations.Length ? signalCalibrations[signalChannel] : null;
    private void RestoreSignalCalibrations(SignalCalibrationSet? settings)
    {
        foreach (var draft in signalCalibrations) draft.Edited -= SignalCalibrationEdited;
        var set = settings ?? SignalCalibrationSet.Voltage;
        set.Validate();
        signalCalibrations = Enumerable.Range(0, set.Count).Select(i => new SignalCalibrationDraft(set.ForChannel(i), () => !IsBusy)).ToArray();
        foreach (var draft in signalCalibrations) draft.Edited += SignalCalibrationEdited;
        Changed(nameof(SignalCalibration));
    }
    private void SignalCalibrationEdited(object? sender, EventArgs e)
    { Changed(nameof(SignalCalibrationOrigin)); InvalidateSignalResult(); }
    private SignalCalibrationSet SnapshotSignalCalibrations()
    {
        var values = new Core.Signals.SignalCalibration[signalCalibrations.Length];
        for (var i = 0; i < values.Length; i++)
        {
            try { values[i] = signalCalibrations[i].Snapshot(); }
            catch (ArgumentException e) { throw new ArgumentException($"通道 {i + 1}：{e.Message}", e); }
        }
        return SignalCalibrationSet.From(values);
    }
}
