using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Core.Units;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private static string TransferOrigin(SignalTransferInput transfer) =>
        (transfer.Spectrum.Source.Header.Origin == SignalOrigin.Hardware ? "硬件" : "模拟") +
        (transfer.Spectrum.Source.Impacts is null ? "连续记录 H1" : "敲击分段 H1");
    public string CurrentFrfOrigin => CurrentSignalTransfer is { } transfer ? TransferOrigin(transfer)
        : HasData ? "导入 FRF（采集方式未记录）" : "尚无频响数据";
    public IReadOnlyList<MultiSourceOption> AnalysisSources => HasSpectra ? MultiSources : [MultiSources[0]];
    public IReadOnlyList<MultiSourceOption> SharedSources => !UseSharedAdvanced && !UsePolyreference && measurements.Any(m => m.Definition.Id == selectedMeasurement?.Id ? HasSpectra : m.Data.Spectra is not null) ? MultiSources : [MultiSources[0]];
    private bool HasSharedInput(Measurement measurement)
    {
        var current = measurement.Definition.Id == selectedMeasurement?.Id;
        return SharedSource.Kind == MultiModeSource.ImpactSpectra ? (current ? spectra : measurement.Data.Spectra) is not null
            : (current ? Data : measurement.Data.Frf)?.SourceUnit.Quantity == FrfQuantity.DisplacementPerForce;
    }
    private string SharedInputOrigin(Measurement measurement)
    {
        var transfer = measurement.Definition.Id == selectedMeasurement?.Id ? CurrentSignalTransfer : measurement.Data.SignalTransfer;
        return SharedSource.Kind == MultiModeSource.ImpactSpectra ? "旧敲击 H1"
            : transfer is not null ? TransferOrigin(transfer) : "导入 FRF";
    }
}
