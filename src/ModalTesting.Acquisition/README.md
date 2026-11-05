# Acquisition

0.6.0 实现 Core 的 `IAcquisitionSource`：`SimulatedImpactSource` 生成确定性双通道电压；`RecordReplaySource` 回放工程内的原始记录；`ImpactRecorder` 检查块连续性、预触发和正向越阈值，完整分段后返回不可变记录。支持取消，无不完整记录输出。

模块只引用 Core。回放模型由 Desktop 通过 Storage 恢复后传入，不让 Acquisition 依赖存储或 WPF。详见[采集架构](../../docs/architecture/acquisition.md)。

0.8.0 增加 Windows x64 的 NI-DAQmx C API 双通道电压适配层与 `VoltageRecorder`，用于物理 USB-4431、±10 V、IEPE 关闭的完整记录采集。内部原生接口可替换，以离线测试验证生命周期。保存实际采样率和设备配置，尚未接入真实敲击/传感器标定；实机验收待完成。见[硬件接入说明](../../docs/hardware/voltage-acquisition.md)。通用时域文件导入及连续示波尚未实现；不得把 FRF 当作实测原始时域记录。
