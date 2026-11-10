using System.IO;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    public bool IsSignalWorkspace => SelectedTab is 9 or 10;
    public string SignalContextLabel => IsFrequencyDraftContext ? "频响草稿" : SelectedTab == 9
        ? IsSignalRecording ? "正在记录" : HasSignalCapturePath ? "最近采集" : "采集任务"
        : SelectedTab == 0 ? "工作流程" : "当前记录";
    public string SignalContextTitle => IsFrequencyDraftContext ? transferDraft is null ? "尚未准备选段" : transferRecordTitle : SelectedTab == 9
        ? HasSignalCapturePath ? Path.GetFileName(SignalCapturePath)
            : SelectedVoltageDevice?.DisplayName ?? "尚未选择设备"
        : SelectedTab == 0 ? WorkflowTitle : SignalRecordTitle;
    public string SignalContextState => IsFrequencyDraftContext ? transferDraft is null ? "待准备" : transferDraft.PersistenceSummary : SelectedTab == 0 ? ProjectState : "信号记录 · " + (SelectedTab == 9 ? SignalCaptureState : SignalIntegritySummary);
    public string SignalContextDetail => IsFrequencyDraftContext ? FrequencyContext : (SelectedTab == 9
        ? HasSignalCapturePath ? SignalCapturePath : "选择保存位置后开始采集。"
        : HasSignalRecording ? SignalFilePath : "打开记录后进行时域和频谱分析。")
        + "\n保存工程将归档本工程的原始信号、分析设置和区段；搬移时携带同名 .data 文件夹。";

    // A running signal task must retain its stop/cancel action when the user visits another page.
    public bool ShowWorkbenchProgress => IsBusy && !(SelectedTab == 9 && IsSignalRecording)
        && !(SelectedTab == 10 && IsSignalProcessing && !IsSignalRecording);
    public string WorkbenchCancelText => IsSignalRecording ? "停止并保存" : "取消当前操作";

    private void RefreshWorkbenchContext()
    {
        foreach (var property in new[] { nameof(IsSignalWorkspace), nameof(ShowMeasurementContext), nameof(ShowSignalContext), nameof(ShowLegacyImpactNavigation), nameof(SignalContextLabel), nameof(SignalContextTitle),
            nameof(SignalContextState), nameof(SignalContextDetail), nameof(ShowWorkbenchProgress), nameof(WorkbenchCancelText) })
            Changed(property);
    }
}
