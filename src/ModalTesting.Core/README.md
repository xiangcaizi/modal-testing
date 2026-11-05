# Core

定义工程、测点及方向、传感器、原始敲击、FRF、模态结果、单位换算和服务接口。管理采集会话、结果失效与重算流程。

当前 Models 和 Units 已实现只读 FRF 与导入模态参数、原始/SI 值及单位来源。模态参数支持可空的带符号质量/刚度、多测点位置和实振型系数。Contracts、Workflows、Validation 按后续流程需要扩展。此模块不引用 WPF、设备 SDK 或具体存储实现。

`SingleModeFitResult` 单独保存本软件的局部拟合：输入来源、拟合频段、频率/阻尼、带符号柔度系数、复数背景、误差、实际频率上的重构及残差。它不复用导入 CMP 的等效质量/刚度含义。

`ModalProject` 是当前工作区的不可变快照，关联 FRF、CMP、已有拟合和显示设置，并验证拟合输入身份、频段和选中阶次。`CurveKind` 在 Core 定义，供显示与持久化共同使用。

0.6.0 增加 Acquisition 模型与流接口：双通道 SI 标定、不可变原始电压、触发位置、独立复核状态和采集会话。工程快照可包含采集记录；当前无硬件来源。0.7.0 增加 SpectralOptions、SpectralAnalysis：不可变谱密度、空值语义、已接受输入身份、兼容检查、输入指纹及工程关联约束。

0.8.0 新增独立硬件电压模型与 `IVoltageDeviceProvider` / `IVoltageStream` 接口，保存设备、输入配置、请求与实际采样率及完整电压记录；不假设传感器灵敏度。旧敲击集合仍只接收模拟/回放来源，硬件电压尚未送入触发或谱分析。

0.9.0 新增 `SpectralFitInput` 与 `SpectralModeFit`：从选定的连续有效 H1 频段确定性地转换为位移/力，保留源谱、转换版本及指纹；拟合输入与工程谱结果必须一致。

0.10.0 新增 `FittedMode`、`MultiModeFitResult`、`MultiModeAnalysis`，保存 2—4 阶参数、初值、背景及来源。重构/残差/误差由参数确定性计算，结果绑定导入 FRF 或敲击转换输入。
