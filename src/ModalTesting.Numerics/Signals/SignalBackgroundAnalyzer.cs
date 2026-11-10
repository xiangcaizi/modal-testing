using ModalTesting.Core.Signals;

namespace ModalTesting.Numerics.Signals;

public static class SignalBackgroundAnalyzer
{
    public const string Algorithm = "signal-background-v1";
    public static SignalBackgroundMetrics Calculate(SignalAnalysisResult result, SignalFrequencyBand band)
    {
        var quality = result.Quality ?? throw new ArgumentException("缺少原始电压质量统计，请重新计算选段。");
        var power = SignalBandAnalyzer.Calculate(result, band);
        var calibration = result.Options.CalibrationForChannel();
        var scale = calibration.ScalePerVolt();
        var peak = result.Spectrum.Skip(1).MaxBy(p => p.PowerDensity);
        var notes = new List<string>();
        if (!result.Options.RemoveMean) notes.Add("未启用分段去均值，频段占比包含直流影响；建议勾选去均值后重算背景。");
        if (power.BinCount < 3) notes.Add("诊断频段不足 3 个频点，频率分辨率不足；请增加 FFT / Welch 分段点数。");
        if (result.AverageCount < 2) notes.Add("仅 1 段谱估计，尚无多段平均。");
        if (quality.OverloadCount > 0) notes.Add("存在疑似削顶，不能据此判定背景改善。");
        if (quality.IsConstant) notes.Add("选段为恒定值，不能视作低噪声合格证据。");
        if (result.Footer.Completion == SignalCompletion.Interrupted) notes.Add("来自中断记录，仅使用完整样本。");
        if (result.Header.Origin == SignalOrigin.Simulation) notes.Add("历史模拟 / 测试数据（非实测）。");
        if (result.Options.RemoveMean && power.BinCount >= 3 && power.SharePercent >= 20 && peak is not null &&
            peak.FrequencyHz >= band.MinimumHz && peak.FrequencyHz <= band.MaximumHz &&
            new[] { 50d, 60d, 100d, 120d }.Any(f => Math.Abs(peak.FrequencyHz - f) <= power.BinWidthHz))
            notes.Add("疑似工频附近能量集中：最高非直流谱点接近 50/60 Hz 或其二倍频，且本频段占比 ≥20%（观察规则，非故障判据）。");
        notes.Add("这是所选区段的背景水平，不是传感器自身噪声或信噪比。频段能量集中不等于已确认电气干扰；不自动滤波。");
        return new(quality.AcRmsVolts, quality.AcRmsVolts * scale, peak?.PowerDensity > 0 ? peak.FrequencyHz : null,
            power, power.Rms / scale, calibration.UnitLabel(), notes);
    }

    public static SignalBackgroundComparison Compare(SignalAnalysisResult current, SignalAnalysisResult baseline,
        SignalBackgroundMetrics currentMetrics, SignalBackgroundMetrics baselineMetrics)
    {
        var checks = new List<SignalBackgroundCheck>();
        void Check(string name, bool same, string detail, bool blocking = true) =>
            checks.Add(new(name, same ? "一致" : blocking ? "待核对" : "差异", detail, !same && blocking));
        var a = current.Header.Channels[current.Options.Channel]; var b = baseline.Header.Channels[baseline.Options.Channel];
        var ca = current.Header.Configuration?.ForPhysicalChannel(a.PhysicalChannel);
        var cb = baseline.Header.Configuration?.ForPhysicalChannel(b.PhysicalChannel);
        var sensorKnown = ca?.Sensor is { } sa && cb?.Sensor is { } sb && sa.SensorId == sb.SensorId && sa.ComponentId == sb.ComponentId;
        Check("传感器 / 分量", sensorKnown, sensorKnown ? $"{ca!.Sensor!.Name} · {ca.Sensor.Component}，档案身份一致"
            : "未确认同一传感器分量；名称相同或物理输入相同不能替代身份核对。");
        Check("标定与换算", current.Options.CalibrationForChannel() == baseline.Options.CalibrationForChannel() &&
            ca?.Sensor?.CalibrationRevision == cb?.Sensor?.CalibrationRevision,
            $"当前 {Calibration(current)} / 标定 v{ca?.Sensor?.CalibrationRevision}；基线 {Calibration(baseline)} / 标定 v{cb?.Sensor?.CalibrationRevision}");
        Check("设备", current.Header.Device == baseline.Header.Device && current.Header.SerialNumber == baseline.Header.SerialNumber,
            $"当前 {current.Header.Device} / {current.Header.SerialNumber}；基线 {baseline.Header.Device} / {baseline.Header.SerialNumber}");
        Check("物理输入", a.PhysicalChannel == b.PhysicalChannel, $"当前 {a.PhysicalChannel}；基线 {b.PhysicalChannel}（允许同一传感器对调通道）", false);
        Check("测点 / 方向", ca?.Point == cb?.Point && ca?.Direction == cb?.Direction, $"当前 {ca?.Point} / {ca?.Direction}；基线 {cb?.Point} / {cb?.Direction}");
        Check("耦合 / IEPE / 量程", a.Coupling == b.Coupling && a.ExcitationAmps == b.ExcitationAmps && a.RangeVolts == b.RangeVolts,
            $"当前 {a.Coupling}, {a.ExcitationAmps * 1000:G6} mA, ±{a.RangeVolts:G6} V；基线 {b.Coupling}, {b.ExcitationAmps * 1000:G6} mA, ±{b.RangeVolts:G6} V");
        Check("采样率与谱参数", Math.Abs(current.Header.ActualRateHz - baseline.Header.ActualRateHz) <= baseline.Header.ActualRateHz * 1e-9 &&
            current.Options.SegmentLength == baseline.Options.SegmentLength && current.Options.Window == baseline.Options.Window &&
            current.Options.OverlapPercent == baseline.Options.OverlapPercent && current.Options.RemoveMean == baseline.Options.RemoveMean,
            $"当前 {Settings(current)}；基线 {Settings(baseline)}");
        Check("选段与平均数", current.Options.SampleCount == baseline.Options.SampleCount && current.AverageCount == baseline.AverageCount,
            $"当前 {current.Options.SampleCount:N0} 点 / {current.AverageCount:N0} 段；基线 {baseline.Options.SampleCount:N0} 点 / {baseline.AverageCount:N0} 段", false);
        Check("来源", current.Header.Origin == baseline.Header.Origin, $"当前 {current.Header.Origin}；基线 {baseline.Header.Origin}");
        var sameSelection = current.Header.Id == baseline.Header.Id && current.Options.Channel == baseline.Options.Channel &&
            current.Options.StartSample == baseline.Options.StartSample && current.Options.SampleCount == baseline.Options.SampleCount;
        Check("不同选段", !sameSelection, sameSelection ? "当前就是基线选段；请打开另一份记录或选择另一段。" : "两个独立选段，可为同一记录的不同时段。");
        Check("基础质量", new[] { current, baseline }.All(r => r.Quality is { IsConstant: false, OverloadCount: 0 } &&
            r.Footer.Completion != SignalCompletion.Interrupted && r.AverageCount >= 2), "要求无疑似削顶、非常量、完整记录且至少 2 段谱平均。");
        Check("频段分辨率", currentMetrics.Band.BinCount >= 3 && baselineMetrics.Band.BinCount >= 3 &&
            current.Options.RemoveMean && baseline.Options.RemoveMean, "诊断频段至少 3 个频点，且两侧均启用分段去均值。");
        var compatible = checks.All(c => !c.BlocksComparison);
        return new(checks, compatible ? Change(currentMetrics.AcRmsVolts, baselineMetrics.AcRmsVolts) : null,
            compatible ? Change(currentMetrics.BandRmsVolts, baselineMetrics.BandRmsVolts) : null);
    }
    private static double? Change(double value, double reference)
    {
        var change = reference > 0 ? (value / reference - 1) * 100 : double.NaN;
        return double.IsFinite(change) ? change : null;
    }
    public static string Settings(SignalAnalysisResult r) => $"{r.Header.ActualRateHz:G9} Hz / {r.Options.SegmentLength} 点 / {r.Options.Window} / 重叠 {r.Options.OverlapPercent}% / 去均值 {r.Options.RemoveMean}";
    private static string Calibration(SignalAnalysisResult result)
    {
        var c = result.Options.CalibrationForChannel();
        return $"{c.Sensitivity:G9} {c.SensitivityLabel()} → {c.UnitLabel()}";
    }
}
