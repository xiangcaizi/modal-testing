using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    public SignalTransferInput? CurrentSignalTransfer { get; private set; }
    public bool CanViewSignalTransfer => !IsBusy && CurrentSignalTransfer is not null;
    public SignalTransferEditorModel CreateSignalTransferEditor() => signalReader is null || IsBusy
        ? throw new ArgumentException("请先打开连续记录并等待当前操作结束。") : new(this, signalReader.Header, SignalOptions());
    public SignalTransferEditorModel CreateSavedTransferEditor()
    {
        var input = CurrentSignalTransfer ?? throw new ArgumentException("当前频响项没有连续 H1 来源。");
        var editor = new SignalTransferEditorModel(this, input.Spectrum.Source.Header, input.Spectrum.Source.Options, true, input.Spectrum.Source.ResponseChannel);
        if (input.Spectrum.Source.Impacts is { } impacts)
        {
            editor.RestoreImpacts(impacts);
            editor.ImpactResponseIndex = impacts.Responses.ToList().IndexOf(input.Spectrum.Source.ResponseChannel);
        }
        editor.Publish([input.Spectrum], input.MinimumHz, input.MaximumHz); editor.TabIndex = 2; editor.ImpactTabIndex = 1; return editor;
    }
    public async Task<bool> ComputeSignalTransferAsync(SignalTransferEditorModel editor)
    {
        if (IsBusy || !editor.CanCompute || signalReader is null || editor.Header.Id != signalReader.Header.Id) return false;
        var options = editor.AnalysisOptions;
        var responses = editor.Responses.Where(r => r.Included).Select(r => r.Index).ToArray();
        using var cancel = new CancellationTokenSource(); signalCancellation = cancel; IsBusy = true; editor.Busy = true; editor.Message = "正在计算，可取消…";
        var progress = BeginSignalProgress("计算多响应 H1");
        try
        {
            var result = await Task.Run(() => editor.IsImpact
                ? new SignalImpactAnalyzer().AnalyzeAsync(signalReader, options, editor.ImpactReview!, cancel.Token, progress)
                : new SignalTransferAnalyzer().AnalyzeAsync(signalReader, options, responses, cancel.Token, progress));
            cancel.Token.ThrowIfCancellationRequested(); editor.Publish(result); return true;
        }
        catch (OperationCanceledException) { editor.ReportOperationNotice("已取消计算，频响结果未更新，可重新计算。"); }
        catch (Exception e) when (IsSignalError(e)) { editor.ReportOperationNotice("H1 计算失败：" + e.Message); }
        finally { signalCancellation = null; EndSignalProgress(); IsBusy = false; editor.Busy = false; }
        return false;
    }
    public bool AddSignalTransferMeasurements(SignalTransferEditorModel editor, bool continueToModalAnalysis = true)
    {
        if (IsBusy || !editor.CanAdd || signalReader?.Header.Id != editor.Header.Id) return false;
        try
        {
            var inputs = editor.Inputs();
            var placeholder = ReusableFrequencyPlaceholder();
            if (measurements.Count + inputs.Length - (placeholder is null ? 0 : 1) > ModalProject.MaximumMeasurements) throw new ArgumentException("加入后频响项将超过 128 个，请新建工程。");
            if (ShowAddCurrentSignalToProject && ProjectSignalRecords.Count >= ProjectSignals.MaximumRecords) throw new ArgumentException("工程原始记录已达上限，请新建工程。");
            var names = measurements.Select(m => m.Definition.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var added = inputs.Select((input, index) =>
            {
                var source = input.Spectrum.Source;
                var baseName = "H1 · " + source.Header.Channels[source.ResponseChannel].Name;
                if (baseName.Length > 65) baseName = baseName[..65];
                var name = baseName; var suffix = 2; while (!names.Add(name)) name = baseName + " (" + suffix++ + ")";
                MeasurementPoint Point(int channel) => source.Setup(channel) is { } setup ? new(setup.Point.Trim(), setup.Direction) : new("");
                var definition = new MeasurementDefinition(index == 0 && placeholder is not null ? placeholder.Definition.Id : Guid.NewGuid(), name, Point(source.ResponseChannel), Point(source.Options.Channel));
                return new Measurement(definition, new(input.Response, view: new(input.Response.MinimumFrequencyHz, input.Response.MaximumFrequencyHz, CurveKind.Magnitude), signalTransfer: input));
            }).ToArray();
            _ = Structure.Nodes(measurements.Where(m => m != placeholder).Concat(added));
            CommitCurrentMeasurement(); AddCurrentSignalToProject();
            if (placeholder is not null)
            {
                measurements.RemoveAll(m => m.Definition.Id == placeholder.Definition.Id);
                measurementDrafts.Remove(placeholder.Definition.Id);
            }
            measurements.AddRange(added);
            LoadMeasurement(added[Math.Clamp(editor.ResultIndex, 0, added.Length - 1)]); AnalysisSource = MultiSources[0]; MarkProjectChanged();
            if (continueToModalAnalysis) SelectedTab = 2; else OpenSavedFrequencyWorkspace();
            StatusText = $"已加入 {added.Length} 个{(editor.IsImpact ? "敲击分段" : "连续")} H1 频响项及原始记录。可独立查看或继续模态拟合；Ctrl+S 保存工程。";
            return true;
        }
        catch (Exception e) when (IsSignalError(e)) { editor.ReportOperationNotice(e.Message); return false; }
    }
    private Measurement? ReusableFrequencyPlaceholder()
    {
        if (measurements.Count != 1 || CurrentMeasurement is not { Name: "测量 1" } definition ||
            definition.Response != new MeasurementPoint("") || definition.Excitation != new MeasurementPoint("") ||
            HasData || impacts.Count > 0 || HasSpectra || Structure.Edges.Count > 0) return null;
        // A partially edited point is user work even before Apply is pressed.
        try
        {
            var pending = MeasurementSetup.ToDefinition(definition.Id);
            if (pending.Name != definition.Name || pending.Response != definition.Response || pending.Excitation != definition.Excitation) return null;
        }
        catch (Exception e) when (e is ArgumentException or FormatException or OverflowException) { return null; }
        return measurements[0];
    }
}
