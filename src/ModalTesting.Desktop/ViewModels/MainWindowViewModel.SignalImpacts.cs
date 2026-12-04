using System.IO;
using ModalTesting.Numerics.Signals;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    public bool CanPreviewSignalImpacts(SignalTransferEditorModel editor) => !IsBusy && signalReader?.Header.Id == editor.Header.Id;
    public async Task<bool> DetectSignalImpactsAsync(SignalTransferEditorModel editor)
    {
        if (IsBusy || !editor.CanDetectImpacts || signalReader?.Header.Id != editor.Header.Id) return false;
        var options = editor.AnalysisOptions; var responses = editor.Responses.Where(r => r.Included).Select(r => r.Index).ToArray(); var settings = editor.ImpactSettings();
        using var cancel = new CancellationTokenSource(); signalCancellation = cancel; IsBusy = true; editor.Busy = true;
        var progress = BeginSignalProgress("识别敲击"); editor.Message = "正在扫描选区并检查候选质量，可取消…";
        try
        {
            var result = await Task.Run(() => new SignalImpactAnalyzer().DetectAsync(signalReader!, options, responses, settings, cancel.Token, progress));
            cancel.Token.ThrowIfCancellationRequested(); editor.PublishImpacts(result); return true;
        }
        catch (OperationCanceledException) { editor.ReportOperationNotice("已取消识别，候选未更新，可再次识别。"); }
        catch (Exception e) when (IsSignalError(e)) { editor.ReportOperationNotice("敲击识别失败：" + e.Message); }
        finally { signalCancellation = null; EndSignalProgress(); IsBusy = false; editor.Busy = false; }
        return false;
    }
    public async Task<bool> PreviewSignalImpactAsync(SignalTransferEditorModel editor)
    {
        if (!editor.CanPreviewImpact || signalReader is null) return false;
        var candidate = editor.SelectedImpact!; var review = editor.ImpactReview!;
        var channels = new[] { editor.ReferenceIndex }.Concat(review.Responses).ToArray();
        using var cancel = new CancellationTokenSource(); signalCancellation = cancel; IsBusy = true; editor.Busy = true;
        BeginSignalProgress("读取敲击波形"); editor.Message = "正在读取敲击波形，可取消…";
        try
        {
            var raw = await Task.Run(() => SignalImpactAnalyzer.ReadAsync(signalReader, channels, candidate.TriggerSample - review.Settings.PreTriggerSamples, editor.Options.SegmentLength, cancel.Token));
            cancel.Token.ThrowIfCancellationRequested();
            if (SignalImpactAnalyzer.Hash(raw) != candidate.SampleFingerprint) throw new InvalidDataException("原始片段与复核快照不一致，请重新识别。");
            var selected = editor.ImpactResponseIndex + 1;
            editor.PublishImpactWaveform([raw[0], raw[selected]], [channels[0], channels[selected]]);
            return true;
        }
        catch (OperationCanceledException) { editor.ReportOperationNotice("已取消读取，波形未更新，可重新读取。"); }
        catch (Exception e) when (IsSignalError(e)) { editor.ReportOperationNotice("波形读取失败：" + e.Message); }
        finally { signalCancellation = null; EndSignalProgress(); IsBusy = false; editor.Busy = false; }
        return false;
    }
}
