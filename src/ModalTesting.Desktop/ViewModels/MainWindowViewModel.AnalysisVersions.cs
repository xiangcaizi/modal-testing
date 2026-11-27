using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;

namespace ModalTesting.Desktop.ViewModels;
public sealed record VersionErrorRow(string Name, double? APercent, double? BPercent, double? DeltaPoints);
public sealed partial class MainWindowViewModel
{
    public IReadOnlyList<ModalAnalysisVersion> AnalysisVersions { get; private set; } = [];
    private ModalAnalysisVersion? versionA, versionB;
    private VersionMode? versionModeA, versionModeB;
    private string analysisVersionName = "分析 A";
    public string AnalysisVersionName { get => analysisVersionName; set { if (!IsBusy) Set(ref analysisVersionName, value); } }
    public ModalAnalysisVersion? VersionA { get => versionA; set { if (!IsBusy && value is not null && AnalysisVersions.Contains(value) && Set(ref versionA, value)) { versionModeA = null; RefreshAnalysisVersions(); } } }
    public ModalAnalysisVersion? VersionB { get => versionB; set { if (!IsBusy && value is not null && AnalysisVersions.Contains(value) && Set(ref versionB, value)) { versionModeB = null; RefreshAnalysisVersions(); } } }
    public VersionMode? VersionModeA { get => versionModeA; set { if (!IsBusy && (value is null || VersionAModes.Contains(value)) && Set(ref versionModeA, value)) Changed(nameof(VersionPairSummary)); } }
    public VersionMode? VersionModeB { get => versionModeB; set { if (!IsBusy && (value is null || VersionBModes.Contains(value)) && Set(ref versionModeB, value)) Changed(nameof(VersionPairSummary)); } }
    public IReadOnlyList<VersionMode> VersionAModes => versionA?.Modes ?? [];
    public IReadOnlyList<VersionMode> VersionBModes => versionB?.Modes ?? [];
    public bool HasAnalysisVersions => AnalysisVersions.Count > 0;
    public string VersionASummary => DescribeVersion(versionA);
    public string VersionBSummary => DescribeVersion(versionB);
    public string VersionComparisonStatus => versionA is not null && versionB is not null ? new ModalVersionComparison(versionA, versionB).Status : "选择版本 A 与 B。历史快照独立于当前频响；差值统一为 B−A。";
    public string VersionPairSummary => versionModeA is null || versionModeB is null ? "请分别指定已重构候选；不按最近频率自动配对。" : versionA!.InputIdentity != versionB!.InputIdentity
        ? "输入不一致，仅查看两侧候选，不计算差值。" : $"人工对照：频率差 {versionModeB.FrequencyHz - versionModeA.FrequencyHz:G6} Hz；阻尼差 {100 * (versionModeB.DampingRatio - versionModeA.DampingRatio):G6} 个百分点。该对照不证明属于同一物理模态。";
    public IReadOnlyList<VersionErrorRow> VersionErrorRows
    {
        get
        {
            if (versionA is null) return [];
            var a = versionA.Errors; var b = versionB?.Errors; var comparable = versionB is not null && new ModalVersionComparison(versionA, versionB).ErrorsComparable;
            return versionA.Snapshot.Measurements.Concat(versionB?.Snapshot.Measurements ?? []).DistinctBy(m => m.Definition.Id).Select(m =>
            { var x = a.GetValueOrDefault(m.Definition.Id); var y = b?.GetValueOrDefault(m.Definition.Id); return new VersionErrorRow(m.Definition.Name, 100 * x, 100 * y, comparable ? 100 * (y - x) : null); }).ToArray();
        }
    }
    private static string DescribeVersion(ModalAnalysisVersion? v)
    {
        if (v is null) return "未选择版本";
        if (v.Single is { } single)
            return $"{v.Name} · {v.Method} · {v.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm}\n{v.MinimumHz:G8}—{v.MaximumHz:G8} Hz · 阶次 {single.Options.MinimumOrder}—{single.Options.MaximumOrder} · {v.Modes.Count} 个已重构候选\n" +
                $"频率容差 {single.Options.FrequencyTolerance:P2} / 阻尼容差 {single.Options.DampingTolerance:P1} / 连续 {single.Options.StableTransitions}；候选规则：{SingleVersionPolicy(v)}\n输入 {v.Snapshot.SelectedMeasurement.Definition.Name} · 标识 {v.InputIdentity[..12]}；完整依据可导出扫描 CSV。";
        var p = v.Snapshot.Polyreference; var s = v.Snapshot.AdvancedSharedModal;
        var settings = p is not null ? $"次数 {p.Scan.Options.MinimumDegree}—{p.Scan.Options.MaximumDegree}；频率 {p.Scan.Options.FrequencyTolerance:P2} / 阻尼 {p.Scan.Options.DampingTolerance:P1} / 参与 MAC {p.Scan.Options.ParticipationMacMinimum:G4} / 连续 {p.Scan.Options.StableTransitions}"
            : $"次数 {s!.Scan.Options.MinimumOrder}—{s.Scan.Options.MaximumOrder}；频率 {s.Scan.Options.FrequencyTolerance:P2} / 阻尼 {s.Scan.Options.DampingTolerance:P1} / 连续 {s.Scan.Options.StableTransitions}";
        if (s?.Consistency is { } c) settings += $"\n候选判据：{(c.Review is null ? "旧规则" : CandidatePolicyNames.Applied(c.Review.Options.NoiseAssumptionsConfirmed) + (c.Review.Options.NoiseAssumptionsConfirmed ? "（已确认条件）" : ""))}；复 MAC ≥ {c.Options.MinimumMac:G4}；整段误差上限 {c.Options.MaximumRelativeError:P1}";
        return $"{v.Name} · {v.Method} · {v.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm}\n{v.MinimumHz:G8}—{v.MaximumHz:G8} Hz · {v.Snapshot.Measurements.Count} 条输入 · {v.Modes.Count} 个已重构候选\n{settings}\n输入标识 {v.InputIdentity[..12]}；完整依据可导出扫描 CSV。";
    }
    public RelayCommand SaveAnalysisVersionCommand { get; private set; } = null!;
    public RelayCommand SaveSingleAnalysisVersionCommand { get; private set; } = null!;
    public RelayCommand RenameAnalysisVersionCommand { get; private set; } = null!;
    public RelayCommand LoadAnalysisVersionCommand { get; private set; } = null!;
    private void InitializeAnalysisVersions()
    {
        SaveAnalysisVersionCommand = new(() => SaveAnalysisVersion(), () => !IsBusy && (UsePolyreference ? Polyreference is not null : UseSharedAdvanced && AdvancedSharedModal is not null));
        SaveSingleAnalysisVersionCommand = new(() => SaveSingleAnalysisVersion(), () => !IsBusy && HasAdvancedScan);
        RenameAnalysisVersionCommand = new(() => RenameAnalysisVersion(), () => !IsBusy && versionA is not null);
        LoadAnalysisVersionCommand = new(() => LoadAnalysisVersion(), () => !IsBusy && versionA is not null);
    }
    public bool SaveAnalysisVersion() => VersionOperation(() =>
    {
        var project = CaptureProject();
        var v = new ModalAnalysisVersion(Guid.NewGuid(), AnalysisVersionName.Trim(), DateTimeOffset.UtcNow, project.Measurements,
            UsePolyreference ? Polyreference : null, !UsePolyreference && UseSharedAdvanced ? AdvancedSharedModal : null);
        AddAnalysisVersion(v);
    });
    public bool SaveSingleAnalysisVersion() => VersionOperation(() =>
    {
        if (!HasAdvancedScan) throw new ArgumentException("请切换到当前频响项的高级识别后再保留版本；当前显示的方法不支持此保存入口。");
        var project = CaptureProject();
        AddAnalysisVersion(new(Guid.NewGuid(), AnalysisVersionName.Trim(), DateTimeOffset.UtcNow, project.Measurements, singleMeasurementId: project.SelectedMeasurement.Definition.Id));
    });
    public string SingleVersionSaveTarget => !HasAdvancedScan ? "当前显示的方法没有可保留的单响应高级结果；历史版本仍可查看。" :
        $"当前工作结果：{CurrentMeasurement!.Name} · 单响应 {AdvancedModal!.Options.MethodLabel} · 已计算 {AdvancedModal!.Options.MinimumHz:G7}—{AdvancedModal.Options.MaximumHz:G7} Hz / 阶次 {AdvancedModal.Options.MinimumOrder}—{AdvancedModal.Options.MaximumOrder}" +
        " · 当前使用" + AdvancedModal.ResultOrigin + "。保留完整计算与当前结果选择。";
    public string SharedVersionSaveTarget => UsePolyreference && Polyreference is { } p ? $"当前工作结果：矩阵 pLSCF · {p.Scan.Input.MinimumHz:G7}—{p.Scan.Input.MaximumHz:G7} Hz。" :
        !UsePolyreference && UseSharedAdvanced && AdvancedSharedModal is { } s ? $"当前工作结果：共享 LSCF · {s.Input.Options.MinimumHz:G7}—{s.Input.Options.MaximumHz:G7} Hz。" : "当前显示的方法没有可保留的高级共同结果；历史版本仍可查看。";
    private void AddAnalysisVersion(ModalAnalysisVersion version)
    {
        AnalysisVersions = ModalAnalysisVersion.Validate(AnalysisVersions.Append(version)); versionB = versionA; versionA = version;
        versionModeA = versionModeB = null; MarkProjectChanged(); StatusText = "已保留命名分析版本；Ctrl+S 写入工程。待扫描参数、未提交勾选和待评估规则不作为计算结果保存。";
    }
    public bool RenameAnalysisVersion() => VersionOperation(() =>
    {
        if (versionA is null) throw new ArgumentException("请选择版本 A。");
        var renamed = versionA.Rename(AnalysisVersionName.Trim());
        AnalysisVersions = ModalAnalysisVersion.Validate(AnalysisVersions.Select(v => v.Id == renamed.Id ? renamed : v));
        versionA = renamed; if (versionB?.Id == renamed.Id) versionB = renamed; MarkProjectChanged();
    });
    public bool DeleteAnalysisVersion(Func<string, bool> confirm)
    {
        if (IsBusy || versionA is not { } target || !confirm($"删除分析版本“{target.Name}”？当前频响和其他版本保留。")) return false;
        return VersionOperation(() => { AnalysisVersions = AnalysisVersions.Where(v => v.Id != target.Id).ToArray(); versionA = AnalysisVersions.FirstOrDefault(); if (versionB?.Id == target.Id) versionB = null; versionModeA = versionModeB = null; MarkProjectChanged(); });
    }
    public bool LoadAnalysisVersion() => VersionOperation(() =>
    {
        if (versionA is null) throw new ArgumentException("请选择版本 A。");
        var copy = ProjectStore.MaterializeVersion(versionA, CaptureProject().Measurements);
        if (versionA.IsSingle)
        {
            if (CurrentMeasurement!.Id != copy.SelectedMeasurement.Definition.Id) SwitchMeasurement(copy.SelectedMeasurement.Definition.Id);
            RestoreAdvanced(copy.SelectedMeasurement.Data.AdvancedModal);
            ShowAnalysisResult(MultiModeSource.ImportedFrf, AnalysisFitKind.Advanced);
        }
        else if (copy.Polyreference is not null) RestorePolyreference(copy.Polyreference);
        else { usePolyreference = false; RestoreSharedAdvanced(copy.AdvancedSharedModal); NotifyCommonMethod(); }
        var prefix = versionA.Name.Length > 65 ? versionA.Name[..65] : versionA.Name;
        var i = 1; do { analysisVersionName = $"{prefix} 副本 {i++}"; } while (AnalysisVersions.Any(v => v.Name == analysisVersionName));
        MarkProjectChanged(); SelectedTab = versionA.IsSingle ? 2 : 7; StatusText = "已载入工作副本，可修改参数后重算；原命名版本保持不变。保留新结果时使用新名称。";
    });
    private bool VersionOperation(Action action)
    {
        if (IsBusy) return false;
        try { action(); ErrorMessage = ""; return true; }
        catch (ArgumentException e) { ErrorMessage = "分析版本：" + e.Message; return false; }
        finally { RefreshAnalysisVersions(); }
    }
    private void RestoreAnalysisVersions(IReadOnlyList<ModalAnalysisVersion> values)
    { AnalysisVersions = values; versionA = values.FirstOrDefault(); versionB = values.Skip(1).FirstOrDefault(); versionModeA = versionModeB = null; analysisVersionName = "分析 A"; RefreshAnalysisVersions(); }
    private void RefreshAnalysisVersions()
    {
        foreach (var n in new[] { nameof(AnalysisVersions), nameof(HasAnalysisVersions), nameof(VersionA), nameof(VersionB), nameof(VersionAModes), nameof(VersionBModes), nameof(VersionModeA), nameof(VersionModeB), nameof(VersionASummary), nameof(VersionBSummary), nameof(VersionComparisonStatus), nameof(VersionPairSummary), nameof(VersionErrorRows), nameof(AnalysisVersionName) }) Changed(n);
        SaveAnalysisVersionCommand?.Refresh(); SaveSingleAnalysisVersionCommand?.Refresh(); RenameAnalysisVersionCommand?.Refresh(); LoadAnalysisVersionCommand?.Refresh();
        if (!ReferenceEquals(versionExportOwner, versionA))
        {
            versionExportOwner = versionA;
            versionExportContent = VersionExportContents.FirstOrDefault()?.Kind ?? ExportContent.Stability;
        }
        Changed(nameof(VersionExportContents)); Changed(nameof(VersionExportContent)); RefreshSingleVersionComparison();
    }
    public async Task<bool> ExportAnalysisVersionAsync(string path, ExportContent content, bool comparison = false, bool overwrite = false)
    {
        if (IsBusy || versionA is null) return false;
        try
        {
            var export = comparison ? ResultExport.PrepareVersionComparison(new(versionA, versionB ?? throw new ArgumentException("请选择版本 B。")), versionModeA?.Key, versionModeB?.Key)
                : ResultExport.Prepare(versionA.Snapshot, new(versionA.IsSingle ? ExportSource.AdvancedModes : versionA.Snapshot.Polyreference is not null ? ExportSource.PolyreferenceModes : ExportSource.AdvancedSharedModes, content, ExportFormat.Csv,
                    ResultSelection: content is ExportContent.DynamicsParameters or ExportContent.DynamicsComparison ? versionA.Single?.CurrentResult switch
                    { SingleModalResultKind.ComplexRefinement=>DynamicsResultSelection.Refinement, SingleModalResultKind.RealModal=>DynamicsResultSelection.RealModal, _=>DynamicsResultSelection.Original } : DynamicsResultSelection.Original,
                    TableLanguage: content is ExportContent.DynamicsParameters or ExportContent.DynamicsComparison or ExportContent.CommonParameters or ExportContent.CommonCurves or ExportContent.CommonContributions or ExportContent.CommonShapes ? DynamicsTableLanguage.Chinese : DynamicsTableLanguage.English));
            IsBusy = true; await new ResultExportWriter().WriteFileAsync(path, export, overwrite); ErrorMessage = ""; StatusText = "已导出历史版本 CSV；当前工作结果保持不变。"; return true;
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { ErrorMessage = "版本导出失败：" + e.Message; return false; }
        finally { IsBusy = false; }
    }
}
