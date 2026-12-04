using System.IO;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    public async Task SaveSignalRegionsAsync(string path, bool comparison = false)
    {
        if (comparison ? !CanExportSignalComparison : !CanSaveSignalRegions) return;
        var reader = signalReader!; var group = SnapshotSignalRegions()!;
        var rows = comparison ? ComparedRegions() : null;
        var band = comparison ? SignalBandComparison : null;
        using var cancel = new CancellationTokenSource(); signalCancellation = cancel; IsBusy = true; ErrorMessage = "";
        var progress = BeginSignalProgress(comparison ? "导出区段比较" : "保存分析集合");
        try
        {
            path = SignalOutputPath(path, comparison ? ".csv" : ".mtsignalset");
            await Task.Run(() => comparison
                ? SignalAnalysisFiles.ExportRegionComparisonAsync(path, reader.FilePath, rows!, cancel.Token, progress, band)
                : SignalAnalysisFiles.SaveRegionsAsync(path, reader.FilePath, SignalRecordingIdentity.From(reader), group, cancel.Token));
            StatusText = comparison ? "已导出勾选区段的频段指标、参考变化、参数、统计量与完整频谱。" : "分析集合已保存；包含区段、频段和参考设置，重开后可复算。原始记录需一同保留。";
        }
        catch (OperationCanceledException) { StatusText = "已取消保存，已有输出文件保留。"; }
        catch (Exception e) when (IsSignalError(e)) { ErrorMessage = "无法保存区段分析：" + SignalOutputError(e); StatusText = "未保存区段分析输出。"; }
        finally { signalCancellation = null; EndSignalProgress(); IsBusy = false; }
    }

    public async Task OpenSignalRegionsAsync(string path)
    {
        if (IsBusy) return;
        using var cancel = new CancellationTokenSource(); signalCancellation = cancel; IsBusy = true; ErrorMessage = "";
        var progress = BeginSignalProgress("读取分析集合");
        try
        {
            var collection = await SignalAnalysisFiles.ReadRegionsAsync(path, cancel.Token);
            var recording = Path.GetFullPath(collection.RecordingFile, Path.GetDirectoryName(Path.GetFullPath(path))!);
            cancel.Token.ThrowIfCancellationRequested();
            if (!File.Exists(recording))
            {
                pendingSignalCollection = collection; Changed(nameof(HasPendingSignalCollection)); SelectedTab = 10;
                StatusText = "集合的原始记录已移动或缺失，请定位同一份记录；当前分析保持不变。"; return;
            }
            await ApplySignalCollectionAsync(collection, recording, cancel.Token, progress);
        }
        catch (OperationCanceledException) { StatusText = "已取消打开集合，当前区段保留。"; }
        catch (Exception e) when (IsSignalError(e)) { ErrorMessage = "无法打开分析集合：" + e.Message; }
        finally { signalCancellation = null; EndSignalProgress(); IsBusy = false; }
    }

    public async Task RelinkSignalCollectionAsync(string recording)
    {
        if (IsBusy || pendingSignalCollection is not { } collection) return;
        using var cancel = new CancellationTokenSource(); signalCancellation = cancel; IsBusy = true; ErrorMessage = "";
        var progress = BeginSignalProgress("核对集合原始记录");
        try { await ApplySignalCollectionAsync(collection, recording, cancel.Token, progress); }
        catch (OperationCanceledException) { StatusText = "已取消定位，当前区段保留。"; }
        catch (Exception e) when (IsSignalError(e)) { ErrorMessage = "无法定位集合原始记录：" + e.Message; }
        finally { signalCancellation = null; EndSignalProgress(); IsBusy = false; }
    }

    private async Task ApplySignalCollectionAsync(SignalRegionCollection collection, string recording, CancellationToken token, IProgress<SignalOperationProgress> progress)
    {
        SignalFileReader? candidate = await Task.Run(() => SignalFileReader.OpenAsync(recording, token, progress), token);
        try
        {
            token.ThrowIfCancellationRequested();
            if (!collection.Identity.Matches(candidate)) throw new FormatException("原始记录身份、采样信息或结束状态不匹配；当前区段保留。");
            await VerifyProjectSignalCandidateAsync(candidate, token);
            AttachSignal(candidate); candidate = null;
            RestoreSignalRegions(collection.Group);
            if (selectedSignalRegion is null) { selectedSignalRegion = SignalRegions[0]; Changed(nameof(SelectedSignalRegion)); }
            LoadSignalRegion(selectedSignalRegion); CaptureSignalDraft();
            pendingSignalCollection = null; pendingSignalRecipe = null; Changed(nameof(HasPendingSignalCollection)); Changed(nameof(HasPendingSignalRecipe));
            SelectedTab = 10; StatusText = "分析集合已载入；区段参数已恢复，请计算勾选区段。";
        }
        finally { candidate?.Dispose(); }
    }
}
