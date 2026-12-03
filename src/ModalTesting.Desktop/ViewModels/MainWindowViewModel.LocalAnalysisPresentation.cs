using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using ModalTesting.Core.Models;
using ModalTesting.Storage.Exports;
using OxyPlot;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private readonly ModalModeFocus localAnalysisFocus = new();
    private AnalysisModeRow? selectedLocalAnalysisMode;
    private FrequencyResponse? localPlotInput;
    private string localPlotHash = "";
    private object? localPresentedResult;
    private MeasurementDefinition? localPresentedMeasurement;
    public ModalPlotSnapshot? LocalAnalysisSnapshot { get; private set; }
    internal bool IsRestoringAnalysisPresentation { get; private set; }
    public AnalysisModeRow? SelectedLocalAnalysisMode
    {
        get => selectedLocalAnalysisMode;
        set
        {
            if (value is null || !AnalysisRows.Contains(value) || !Set(ref selectedLocalAnalysisMode, value)) return;
            localAnalysisFocus.Select(LocalAnalysisSnapshot?.Fingerprint, AnalysisRows.Select(LocalModeKey), LocalModeKey(value));
            UpdateLocalAnalysisModeMarkers();
        }
    }
    internal static string LocalModeKey(AnalysisModeRow row) => "local:" + row.Number.ToString(CultureInfo.InvariantCulture);
    internal static ModalPlotMode LocalMode(AnalysisModeRow row) => new(row.Number, LocalModeKey(row), row.FrequencyHz, row.DampingPercent / 100);
    internal bool PrepareLocalAnalysisExport()
    {
        if (IsBusy || !HasLocalAnalysisResult) return false;
        var source = IsJointAnalysis ? ExportSource.JointFit : AnalysisSource.Kind == MultiModeSource.ImportedFrf ? ExportSource.ImportedFit : ExportSource.ImpactFit;
        SelectedExportSource = ExportSources.Single(s => s.Kind == source);
        SelectedExportContent = ExportContents.Single(c => c.Kind == ExportContent.Parameters);
        ShowExportDiagnostics = false; SelectedTab = 6; return true;
    }
    private void RefreshLocalAnalysisPresentation()
    {
        var result = (object?)AnalysisSingle ?? AnalysisJoint;
        if (ReferenceEquals(result, localPresentedResult) && Equals(CurrentMeasurement, localPresentedMeasurement)) return;
        localPresentedResult = result; localPresentedMeasurement = CurrentMeasurement;
        LocalAnalysisSnapshot = null;
        var rows = AnalysisJoint is { } joint
            ? joint.Fit.Modes.Select((m, i) => new AnalysisModeRow(i + 1, m.FrequencyHz, m.DampingPercent, m.StaticCompliance)).ToArray()
            : AnalysisSingle is { } single ? [new AnalysisModeRow(1, single.FrequencyHz, single.DampingPercent, single.StaticCompliance)] : [];
        if (result is not null && CurrentMeasurement is { } definition)
        {
            var input = AnalysisSingle?.Input ?? AnalysisJoint!.Fit.Input;
            // Cache by immutable input object; a reopened equivalent input gets the same viewing identity.
            if (!ReferenceEquals(localPlotInput, input))
            {
                using var stream = new MemoryStream();
                using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
                    foreach (var sample in input.Samples) { writer.Write(sample.FrequencyHz); writer.Write(sample.Value.Real); writer.Write(sample.Value.Imaginary); }
                localPlotHash = Convert.ToHexString(SHA256.HashData(stream.ToArray())); localPlotInput = input;
            }
            var low = AnalysisSingle?.MinimumFrequencyHz ?? AnalysisJoint!.Fit.MinimumFrequencyHz;
            var high = AnalysisSingle?.MaximumFrequencyHz ?? AnalysisJoint!.Fit.MaximumFrequencyHz;
            LocalAnalysisSnapshot = new($"local:{definition.Id}:{AnalysisSource.Kind}:{AnalysisMethod.Kind}:{localPlotHash}", low, high,
                IsJointAnalysis ? "多模态联合拟合" : "单模态拟合",
                [new(definition, CommonModalSnapshot.Point(definition.Response), CommonModalSnapshot.Point(definition.Excitation),
                    input.Samples.Where(s => s.FrequencyHz >= low && s.FrequencyHz <= high).ToArray(),
                    AnalysisSingle?.Samples ?? AnalysisJoint!.Fit.Samples, AnalysisSingle?.RelativeError ?? AnalysisJoint!.Fit.RelativeError)]);
        }
        else { localPlotInput = null; localPlotHash = ""; }
        var key = localAnalysisFocus.Resolve(LocalAnalysisSnapshot?.Fingerprint, rows.Select(LocalModeKey));
        AnalysisRows = rows;
        selectedLocalAnalysisMode = rows.FirstOrDefault(row => LocalModeKey(row) == key);
        Changed(nameof(AnalysisRows)); Changed(nameof(SelectedLocalAnalysisMode)); Changed(nameof(LocalAnalysisSnapshot));
    }
    private void UpdateLocalAnalysisModeMarkers()
    {
        if (!HasLocalAnalysisResult) return;
        foreach (var plot in new[] { AnalysisResultPlot, AnalysisResidualPlot }.OfType<PlotModel>())
            ModalResultPlots.MarkMode(plot, SelectedLocalAnalysisMode is { } row ? LocalMode(row) : null);
    }
}
