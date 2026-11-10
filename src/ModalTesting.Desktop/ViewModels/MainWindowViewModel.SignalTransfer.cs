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
        if (input.Spectrum.Source.Impacts is { } impacts) editor.RestoreImpacts(impacts);
        editor.Publish([input.Spectrum], input.MinimumHz, input.MaximumHz); editor.TabIndex = 2; editor.ImpactTabIndex = 1; return editor;
    }
    public async Task ComputeSignalTransferAsync(SignalTransferEditorModel editor)
    {
        if (IsBusy || !editor.CanCompute || signalReader is null || editor.Header.Id != signalReader.Header.Id) return;
        var options = editor.AnalysisOptions;
        var responses = editor.Responses.Where(r => r.Included).Select(r => r.Index).ToArray();
        using var cancel = new CancellationTokenSource(); signalCancellation = cancel; IsBusy = true; editor.Busy = true; editor.Message = "正在计算，可取消…";
        var progress = BeginSignalProgress("计算多响应 H1");
        try
        {
            var result = await Task.Run(() => editor.IsImpact
                ? new SignalImpactAnalyzer().AnalyzeAsync(signalReader, options, editor.ImpactReview!, cancel.Token, progress)
                : new SignalTransferAnalyzer().AnalyzeAsync(signalReader, options, responses, cancel.Token, progress));
            cancel.Token.ThrowIfCancellationRequested(); editor.Publish(result);
        }
        catch (OperationCanceledException) { editor.Message = "已取消计算，工程和原始记录保持原样。"; }
        catch (Exception e) when (IsSignalError(e)) { editor.Message = "H1 计算失败：" + e.Message; }
        finally { signalCancellation = null; EndSignalProgress(); IsBusy = false; editor.Busy = false; }
    }
    public bool AddSignalTransferMeasurements(SignalTransferEditorModel editor, bool continueToModalAnalysis = true)
    {
        if (IsBusy || !editor.CanAdd || signalReader?.Header.Id != editor.Header.Id) return false;
        try
        {
            var inputs = editor.Inputs();
            if (measurements.Count + inputs.Length > ModalProject.MaximumMeasurements) throw new ArgumentException("加入后频响项将超过 128 个，请新建工程。");
            if (ShowAddCurrentSignalToProject && ProjectSignalRecords.Count >= ProjectSignals.MaximumRecords) throw new ArgumentException("工程原始记录已达上限，请新建工程。");
            var names = measurements.Select(m => m.Definition.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var added = inputs.Select(input =>
            {
                var source = input.Spectrum.Source;
                var baseName = "H1 · " + source.Header.Channels[source.ResponseChannel].Name;
                if (baseName.Length > 65) baseName = baseName[..65];
                var name = baseName; var suffix = 2; while (!names.Add(name)) name = baseName + " (" + suffix++ + ")";
                MeasurementPoint Point(int channel) => source.Setup(channel) is { } setup ? new(setup.Point.Trim(), setup.Direction) : new("");
                var definition = new MeasurementDefinition(Guid.NewGuid(), name, Point(source.ResponseChannel), Point(source.Options.Channel));
                return new Measurement(definition, new(input.Response, view: new(input.Response.MinimumFrequencyHz, input.Response.MaximumFrequencyHz, CurveKind.Magnitude), signalTransfer: input));
            }).ToArray();
            _ = Structure.Nodes(measurements.Concat(added));
            CommitCurrentMeasurement(); AddCurrentSignalToProject(); measurements.AddRange(added);
            LoadMeasurement(added[0]); AnalysisSource = MultiSources[0]; MarkProjectChanged();
            if (continueToModalAnalysis) SelectedTab = 2; else OpenSavedFrequencyWorkspace();
            StatusText = $"已加入 {added.Length} 个{(editor.IsImpact ? "敲击分段" : "连续")} H1 频响项及原始记录。可独立查看或继续模态拟合；Ctrl+S 保存工程。";
            return true;
        }
        catch (Exception e) when (IsSignalError(e)) { editor.Message = e.Message; return false; }
    }
}
