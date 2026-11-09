# 自有工程格式 .mtproj

应用版本：0.30.0；写入工程格式版本：12，兼容读取版本 1—11。实现位于 `Storage/Projects/ProjectStore.cs` 及扩展文件，快照模型为 `Core/Models/ModalProject.cs`。

## 容器和版本

工程为单个 UTF-8 JSON 文件，不是 CutPro 的工作空间格式。最多 64 MiB、JSON 深度最多 32；不接受注释、尾逗号、重复属性、未知属性、缺失必填字段或非有限数。字段名区分大小写，采用 camelCase。

旧版根对象包含以下字段；版本 8 将逐项测量字段移入 measurements（见下节），根级对应字段为 null。除兼容旧版的 `acquisition`、`spectral`、`rawVoltage`、`spectralFit` 与 `multiMode` 外，允许为空的字段仍须显式出现：

| 字段 | 内容 |
| --- | --- |
| format | 固定 `modal-testing-project` |
| version | 写入整数 `12`；支持读取 `1`—`12`，未知版本拒绝 |
| applicationVersion | 写入程序的程序集版本 |
| savedUtc | 带零时区偏移的有效保存时间 |
| frf | 原始 FRF 数据和单位来源；无数据时 null |
| cmp | 原始 CMP 参数、位置和单位来源；无数据时 null |
| fit | 本软件局部拟合结果；没有结果时 null |
| view | 已应用显示频段和曲线类型；无 FRF 时 null |
| selectedModeNumber | 当前 CMP 选中阶次，从 1 起；未选中时 null |
| acquisition | 版本 2 的已应用采集设置与原始记录；可 null 或缺省，表示无采集内容 |
| spectral | 版本 3 的谱处理选项与结果；可 null 或缺省，表示默认选项且无谱结果 |
| rawVoltage | 版本 4 的一条完整 USB-4431 电压记录；可 null 或缺省，表示无硬件电压记录 |
| spectralFit | 版本 5 的敲击 H1 转换及局部拟合；可 null 或缺省，表示无敲击拟合 |
| multiMode | 版本 6 的一组 2—4 阶联合拟合及来源；可 null 或缺省 |

版本 1 不含采集内容，读取为无采集会话；若携带非空 acquisition 则拒绝。版本 1/2 不接受非空 spectral，版本 1/2/3 不接受非空 rawVoltage，版本 1—4 不接受非空 spectralFit，版本 1—5 不接受非空 multiMode，版本 1—6 不接受非空 multiMode.assessment。保存一律写入版本 12；桌面读取版本 1—11 后，保存会进入另存为，禁止覆盖其原路径。0.29.0 及更早程序不支持版本 12。未知转换或拟合算法标识也拒绝加载，以免用不同模型解释旧参数。

## 版本 8 测量集合

新增根字段 `measurements`（1—128 项）和 `selectedMeasurementId`（必须匹配其中一项）。数组顺序保留；每项含必填 `id`、`name`、`response`、`excitation`、`frf`、`fit`、`view`、`acquisition`、`spectral`、`spectralFit`、`multiMode`，后七项的数据结构与历史版本相同，可 null。

`id` 为非空且唯一 GUID，`name` 为最多 80 字的单行非空名称，忽略大小写后仍须唯一。两个测点对象都含 `code`（最多 80 字，可空字符串表示未设置）、`direction`（Unknown/PositiveX/NegativeX/PositiveY/NegativeY/PositiveZ/NegativeZ）和 `xMetres/yMetres/zMetres`（三个有限数值或全部 null）。方向缺省时为 Unknown，坐标缺省时为 null。坐标使用工程共同笛卡尔坐标系，不自动根据方向翻转曲线。

根级 `frf/fit/view/acquisition/spectral/spectralFit/multiMode` 必须为 null；根级 `cmp/selectedModeNumber/rawVoltage` 保持工程公共数据。拒绝根级和集合内同时携带测量数据、重复身份/名称、无效选中项以及任何非选中项中的损坏结果。版本 1—7 不接受非空集合字段；旧工程按原规则读取后迁移为一个几何未设置的测量项。下一次保存使用当前格式 12。

限制为每项最多 100 条原始敲击、100 万双通道点，同时整个工程受 64 MiB 总限额约束。并非每项可以分别写到 64 MiB。所有已保存结果保持原数值，不在迁移时重算。实现和状态切换见[测量集合架构](../architecture/measurements.md)。

## 数据定义

`frf`：`source` 保存来源文字，`unit` 为支持的单位符号，`unitOrigin` 为 `FileHeader` 或 `UserSelection`；`samples` 是 `{frequencyHz, real, imaginary}` 对象数组，数值为**原文件单位下的值**，2—200000 点。重新打开时按保留的单位换算到 SI，避免再次缩放已经归一化的数据。

`cmp`：`source`、`unit`（METRIC / IMPERIAL）、`unitOrigin`、`locations`、`modes`。每阶包含 `frequencyHz`、`dampingRatio`、`mass`、`stiffness`、`shape`。质量和刚度同时为数值或同时 null；带符号数值、原始测点位置和系数保留。使用原单位存储，重开时计算 SI 值。最多 10000 阶、10000 点及 200000 个振型系数。

`fit`：`algorithm` 固定 `isolated-receptance-v1`，另存 `minimumHz`、`maximumHz`、`frequencyHz`、`dampingRatio`、`compliance`、`backgroundReal`、`backgroundImaginary`、`relativeError`、`variationError`、`samples`、`warnings`。柔度、背景和重构响应为 m/N；误差和阻尼保存比值，不保存百分数。拟合点数 12—20000，每点须与输入频段中的实际频率一一对应。重开后拟合结果绑定到同一份恢复的 FRF，残差重新由输入减重构计算。

`view` 包含 `minimumHz`、`maximumHz` 和 `curve`（Magnitude / Phase / Real / Imaginary），须位于 FRF 范围内且包含至少两个点。显示频段可以不同于结果的拟合频段；两者分别保存。文本框中尚未应用的编辑、鼠标缩放/拖动、当前页签不保存。

`acquisition` 包含 `settings`、`records`。设置字段为 `sampleRateHz`、`sampleCount`、`preTriggerSamples`、`triggerNewtons`、`force`、`response`；每个通道含 `name`、`point`、`direction`、`quantity`（Force / Acceleration）、`voltsPerUnit`（V/SI）、`rangeVolts`（正量程端点）。设置约束见[采集架构](../architecture/acquisition.md)。

每条记录含 `id`（非空且会话内唯一 GUID）、`capturedUtc`、`origin`（Simulation / Replay）、`source`、本条 `settings`、`startSample`（原流内起始序号）、`samples`（`{forceVolts,responseVolts}` 原始双通道电压数组）、`decision`（Pending / Accepted / Rejected）、`reason`。拒绝原因非空且不超过 500 字符，其他状态原因须为空。点数须等于本条设置，触发前一采样低于阈值且触发点达到阈值，数值有限且不超过对应电压量程。质量提示、SI 显示和触发序号在重开时由原始记录计算，不保存冗余结果；来源说明不影响回放算法。

最多 100 条原始记录、合计 100 万个双通道点，独立受全文件 64 MiB 上限约束。采集当前选中行、模拟场景及运行状态不保存；重开默认选择最后一条。该敲击集合仍只支持模拟/回放来源；硬件未标定电压单独存入 rawVoltage，不冒充已标定敲击。

所有数据数组直接包含在工程中。`source` 仅作溯源展示，读取工程时不会访问这个路径；移动工程或移除原始 FRF/CMP 不影响重开。每个测量项保存一份 FRF、最多一个导入 FRF 局部拟合、敲击记录、一组平均谱、最多一个敲击拟合及一份联合结果；整个工程保留一份独立 CMP，没有自动 FRF/CMP 配对。

## 读写和异常

读取完成 JSON、单位、数值、点数及关联关系校验后，界面才一次替换当前工程。读取失败或取消保留当前数据、工程路径和未保存状态。保存结果按记录恢复，不自动重新识别或宣称获得新的精度验证；重新拟合必须显式启动。

写入先生成完整内容，再在目标同一目录创建独占、唯一名称的临时文件。内容写完并刷新到磁盘后检查取消令牌：目标存在时使用 `File.Replace`，新目标使用不覆盖的 `File.Move`。替换失败不回退为删除旧文件再写。临时文件尽力清理；若清理因占用失败，它不会被当作工程加载。提交文件替换以后才到来的取消不再报告“未保存”。

当前面向 Windows 本地文件系统，没有自动备份、多进程冲突合并或网络存储断电保证。另存为可用于保留不同实验阶段。工程文件仍需常规备份；本格式没有防篡改签名。

实现参考微软关于 [严格 JSON 与重复属性](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-10/libraries)和 [File.Replace](https://learn.microsoft.com/en-us/dotnet/api/system.io.file.replace?view=net-10.0) 的说明。实际写入保护与往返验证见[工程验收](../requirements/project-persistence.md)。

## 版本 3 谱分析

`spectral` 含 `window`（Rectangular / PeriodicHann）、`removePreTriggerMean` 和可空 `result`。结果含 `algorithm`（impact-h1-v1）、`inputFingerprint`（SHA-256）、按原会话顺序的 `recordIds` 及 `bins`。每个 bin 是 `{force,response,crossReal,crossImaginary}`，均为单边平均谱密度 SI/Hz；数组长度为 floor(N/2)+1，频率由 k fs/N 恢复。H1/相干、缺口和质量提示由平均谱重新派生，不保存重复数值。

来源 ID 须恰好等于全部已接受记录；输入兼容、非过载、谱有限非负及互谱约束均须通过。指纹覆盖处理选项及所有输入记录，改动原始波形或标定却保留旧谱会拒绝加载。该校验不是签名；载入不重新执行 FFT，也不证明缓存结果未被修改。修改已接受集合或选项时 Desktop 清空旧谱，重新计算后保存新结果。H1 曲线类型、缩放和所选页签不保存。详见[算法规格](../algorithms/impact-spectra.md)。

## 版本 4 硬件原始电压

`rawVoltage` 含 `id`、`completedUtc`、`device`、`settings`、`actualRateHz` 和 `samples`。设备包含 `name`、`product`（USB-4431）、`serialNumber`、`isSimulated`（必须 false）与 `inputChannels`。设置包含 `deviceName`、`channel1`、`channel2`、`requestedRateHz` 和 `sampleCount`；两输入均有 `physicalChannel`、`coupling`（DC/AC）、`rangeVolts`（当前固定 10）、`excitationAmps`（当前固定 0）。

样本为 `{channel1Volts,channel2Volts}` 有限电压对，顺序对应两个输入，必须恰好等于 sampleCount（256—262144）。保留超量程电压并重新派生过载提示，不裁剪。请求和实际采样率均为 double、1000—102400 Hz；横轴按 `i / actualRateHz` 恢复。完成时间不是首个样本的绝对时间。全部字段必填，不猜测灵敏度或缺失采样率。

设备必须与设置同名、两通道不同且属于设备；不接受模拟来源。原有敲击模型和谱指纹编码没有变化。硬件电压不参与旧谱的平均与校验，也不会在打开工程时访问设备或启动采集。整个工程仍受 64 MiB 上限约束。

## 版本 5 敲击频响拟合

`spectralFit` 包含 `conversion`（固定 `accelerance-to-receptance-v1`）、`sourceFingerprint`（SHA-256）与非空 `fit`。内层 `fit` 与已有拟合字段一致，包含实际首末频点、拟合算法、参数、重构样本及质量提示；它引用 `spectral.result`，不引用根级 `frf`。两个拟合可以同时存在。

重开时由保存的实际频段重新生成位移/力复数输入，来源标记为 `UnitOrigin.Derived`；不用额外保存重复输入数组。源指纹覆盖转换版本、谱算法、既有输入指纹及全部频点的频率和谱密度。采用 .NET BinaryWriter 的 UTF-8 字符串（带长度）、小端 double 编码，SHA-256 转为大写十六进制。频段包含至少 12 个连续有效 H1 点且起点大于 0；拟合样本须恰好对应全部转换频点，固有频率严格位于内部。

缺少源谱、转换/拟合版本未知、指纹不匹配、频段或重构频点错配均拒绝打开，不静默删除不一致结果。读取不重新计算 FFT 或重新拟合，指纹也不构成防篡改签名。原版本 3 的谱输入指纹保持原编码，因此旧工程无需预先迁移；0.9.0 使用版本 5，当前版本另见下一节。完整转换和失效规则见[敲击拟合规格](../algorithms/spectral-modal-fitting.md)。

## 版本 6 联合模态拟合

`multiMode` 包含 `source`（ImportedFrf / ImpactSpectra）、可空 `conversion`、`sourceFingerprint` 与非空 `fit`。导入来源必须有根级 frf，conversion 必须 null；敲击来源必须有谱结果且 conversion 为 accelerance-to-receptance-v1。

fit 含 `algorithm`（joint-receptance-v1）、`minimumHz`、`maximumHz`、`initialFrequencies`（2—4 个）、`modes`（数量一致）、`backgroundReal`、`backgroundImaginary`。每个 mode 含 `frequencyHz`、`dampingRatio`、`staticCompliance`（m/N），不保存质量或刚度。各参数须在支持的搜索区间内，拟合点数至少为 12×阶数且最多 20000。

重构曲线、残差、误差和质量提示由已保存参数与输入确定性重建，不重复缓存，不重新优化。导入源指纹覆盖算法、来源文本、单位符号、单位来源枚举整数及完整 SI 频率/实部/虚部；二进制编码同前。敲击源复用原转换指纹。错误来源、版本、指纹或参数拒绝加载。格式 6 首次引入此字段，旧的 1—5 无联合结果时正常读取；不是防篡改签名。详见[联合拟合规格](../algorithms/joint-modal-fitting.md)。

## 版本 7 扰动检查

`multiMode.assessment` 可缺省或 null。非空时包含：

- `algorithm = joint-sensitivity-v1`；`automaticSeeds` 布尔值；自动初值时 `candidateAlgorithm = magnitude-prominence-v1`，手动时为 null。
- `trials` 严格四项，依次 `LowerSeeds`、`HigherSeeds`、`TrimLow`、`TrimHigh`。每项包含 `kind`、`fit`、`failure`。
- 成功时 `fit` 为上节完整联合拟合参数，`failure` 为 null；失败时 `fit` 为 null，`failure` 是 1—1000 字符非空原因。

加载时复用主结果输入重建试验结果，校验每次实际初值和频段与规定扰动完全相符；再重算频率/阻尼/柔度变化及原频段误差。不保存比较指标、通过标志或重复输入。旧版工程不会被补造检查记录。来源关联与失效规则沿用主联合结果。详见[自动分析规格](../algorithms/automatic-modal-analysis.md)。

## 版本 9 共同模态

根级 `sharedModal` 可 null/缺省，存在时必须包含：`algorithm`、`normalization`、`source`（ImportedFrf/ImpactSpectra）、`referenceConfirmed`（true）、有序 `measurementIds`、`inputFingerprint`、`minimumHz/maximumHz`、`initialFrequencies`、`modes`、`channels`。

`modes` 含 2—4 组 `frequencyHz/dampingRatio`；`channels` 含对应测点 ID、每阶实 `coefficients`（m/N）及 `backgroundReal/backgroundImaginary`（m/N），顺序必须与 IDs 一致。算法为 `shared-receptance-v1`，归一化为 `axis-corrected-max-abs-anchor-positive-v1`。

不重复存储重构曲线、误差或振型数组，读取时按参数重构并恢复稳定锚点。指纹包含来源、顺序、元数据、输入值、频段与初值；不一致拒绝整个工程，不静默丢弃结果。版本 1—8 不接受非空共同结果。文件总大小仍限制为 64 MiB。

## 版本 10 显式结构连线

根级 `structure` 可 null/缺省；存在时为 `{ "format": "measured-edges-v1", "edges": [{ "start": "测量项 GUID", "end": "测量项 GUID" }] }`。空结构写为 null，不改变旧工程的几何解释。

最多 512 条无向边，端点须为现有两个不同测量项；重复边（含反向）拒绝。坐标直接引用对应响应测点的 XYZ（m），要求完整、有限、绝对值 ≤ 10⁹ m，且边两端最大轴向差 ≥ 10⁻¹² m。缺少坐标、孤立引用、未知字段或格式均拒绝，不静默删边。版本 1—9 拒绝非空结构字段；读取这些版本不会自动生成连线。

几何可独立于共同结果保存；某连接端点未参与共同结果时保留原形，但不生成变形。显示相位、投影、幅度、速度、播放状态和查看阶次不写入文件，重开使用默认显示并保持暂停。整个文件仍受 64 MiB 限制。

## 版本 11 连续采集通道配置

根级 `signalSetup` 可 null/缺省；非空时包含配置 `id/revision/channels`，字段与 [MTSIGNAL v2 的 setup](mtsignal.md) 一致。版本 1—10 拒绝非空配置；读取旧工程只为未来采集建立新的电压通道身份，不对旧数据补造档案。

逻辑通道、传感器和分量 ID 保存重开后不变。v11 配置不含原始记录、分析集合或物理端口绑定；实际路由与硬件信息随每条 MTSIGNAL 记录保存。v11 仅接受两个通道。

## 版本 12 可变通道与输入绑定

`signalSetup.channels` 支持 1—64 项，每项增加可选 `inputChannel`（非空字符串，最多 256 字符）；缺省/null 表示尚未选择。已绑定物理输入不允许重复。稳定通道 ID、传感器分量和物理绑定随整条配置重排，采集快照的实际路由必须与非空绑定一致。

版本 1—11 拒绝超过两项的非空配置及非空 `inputChannel`。保存统一写 v12；桌面读取旧版后另存新版，保留原文件。0.29.0 及更早程序不支持 v12。工程仍不包含连续信号样本、分析方案及集合；设备可用性在开始采集前核对，读取工程不访问硬件。
