# 自有工程格式 .mtproj

v43（0.79.0）：单模态/联合/局部共同结果增加可选 `searchSettings.bounds`，逐阶键为 1、2…；每项保存频率和阻尼比上下限。`ModalScanOptions` 和 `PolyreferenceScanOptions` 增加可选 `dampingRange.minimumRatio/maximumRatio`，null 保持原 0—0.2 筛选及旧指纹。工程和命名版本均检查版本门槛。旧文件不携带这些字段时按原算法设置还原，不重新拟合。矩阵有界实模态新算法 `matrix-real-modal-user-bounds-v3` 保留未截断初始阻尼；继续读取 v2 的原截断初值语义。

0.53 新增 `advancedModal.candidateReview`，保存单响应候选复核的算法/已应用条件、H1 来源指纹及完整逐阶留数估计。打开重建依据但不拟合，旧扫描缺省保持旧规则；版本低于 29 时不接受非空字段。详见[候选算法与保存](../algorithms/single-candidate-review.md)。

应用版本：0.78.12；写入工程格式版本：42，支持读取版本 1—42。

v42：可选 `workbench.singleAnalysis` 保存单条模态查看位置，每项为 `measurementId`、`source`（`MultiModeSource`）和 `method`（0 单模态、1 局部联合、2 高级识别）。至多 128 项，频响项 ID 必须存在且唯一，来源和方法须为合法枚举值；缺省或空清单沿用旧工程默认结果选择。它只保存导航，不保存未提交数值文本，不修改拟合结果。低于 v42 的工程不能携带该非空字段。`commonMethod` 继续使用既有字段，允许恢复尚未计算的方法。旧工程另存新版，原文件保留。

v41：`advancedSharedModal.realRefinement` 保存单参考多响应实模态精修，算法 `simo-real-modal-variable-projection-user-bounds-v1`。复用已有精修数据结构与边界校验，额外要求留数实部为零、实贡献有限；与 `refinement` 复数结果分槽存储，禁止交叉算法。共享极点的 `currentResult=2` 必须有对应实模态结果。当前结果及命名分析版本均保存，不重新优化；共同归一化 m/c/k 与参与分量由已保存测量定义和系数派生。低于 v41 的工程（包括命名版本）拒绝携带该非空字段。

v40：共同复数精修算法 `simo-variable-projection-user-bounds-v2` 保存 `searchSettings`、`seeds`、`initialWeightedError`，用逐阶范围取代旧内部范围。耦合实模态算法 `matrix-real-modal-user-bounds-v2` 增加 `searchSettings`、`initialModes`（截断后的频率／阻尼及完整静态向量）、`initialRelativeError`。范围与初值按极点键对应，固定参数上下限相等；停止原因独立于触界状态。加载按已存参数重构，不运行优化。低于 v40 的工程及命名分析版本不能携带这些字段或新算法。旧算法保留原义。

v39：`advancedSharedModal.currentResult` 和 `polyreference.currentResult` 保留当前结果（Original=0 / ComplexRefinement=1 / RealModal=2）。共享极点仅允许 0/1，多参考仅允许 0/2；所选精修必须存在，扫描未重构时只能为 0。缺省按旧工程原重构解释，不自动采用已有精修，不运行拟合。命名版本同样保留选择。多个共同方法共存时，`workbench.commonMethod`（局部=0 / 共享极点=1 / 矩阵=2）记录当前方法；缺省按旧恢复逻辑读取，恢复方法后同步该方法已应用频段。低于 v39 的文件不允许携带非空选择；旧工程另存升级。

v38：`advancedModal.refinement` 新算法 `siso-variable-projection-user-bounds-v3` 必须携带 `searchSettings`（seedSource: Original/PreviousComplex、frequencyPercent、minimumDampingRatio、maximumDampingRatio、bounds）、`seeds`（poleKey/frequencyHz/dampingRatio）、`initialWeightedError`。范围字段和固定参数规则同 v37 实模态；频率为正，阻尼严格在 (0,1)，已计算参数须在保存范围内。初始误差为投影并重解留数后的本次加权目标；stop 不允许用 Boundary 替代停止原因。工作测量与命名版本均校验；低于 v38 或旧算法不能伪带这些字段。删除一种精修不会移除另一种模型的已保存来源记录。

v37：单条频响 `advancedModal.realModal` 增加算法 `real-modal-bounded-variable-projection-v2`、`searchSettings` 和 `initialRelativeError`。settings 保存 seedSource（Original / ComplexRefinement / PreviousRealModal）、frequencyPercent、minimumDampingRatio、maximumDampingRatio 和逐阶 bounds（poleKey、minimumFrequencyHz、maximumFrequencyHz、minimumDampingRatio、maximumDampingRatio）。范围允许上下限相等表示固定，实际模式必须在对应范围内；阻尼严格在 (0,1)。种子记录投影前初值，seedSource 字符串为 original/refinement/real-modal。新结果 stop 不得用 Boundary，逐阶触界由结果与应用范围重建。新算法必须有有效设置和初始误差，旧 v1 不能伪带这些字段。工作结果和命名版本均检查版本，低于 v37 不接受新字段/算法。派生触界列表与 m/c/k 不写入工程。未计算草稿不保存。

v36：`advancedModal.currentResult`（Original / ComplexRefinement / RealModal）记录当前显示与导出的结果，工作测量和命名版本均保留。缺省按旧 `refinementAdopted` 恢复；不因存在 realModal 自动选择它。选择的数据缺失、枚举无效或低于 v36 的文件携带此字段均拒绝。计算成功后显式选择新结果，质量评估不作为选择门槛；旧采用标记只为兼容保留。派生等效 m/c/k 不序列化、不在加载时重新拟合。

v35：顶层与命名版本的 `polyreference.realModal` 保存矩阵实模态拟合，见[矩阵模型格式](matrix-dynamics-model.md)。

v34：`advancedModal.realModal` 可选，保存实模态拟合的 algorithm、sourceFingerprint、minimumHz/maximumHz、basis（TransferUnitMass=0 / DrivingPoint=1）、forcePolarity（±1）、seedSource、seeds、modes、upperResidual/lowerResidual、iterations、stop。种子包含 poleKey/frequencyHz/dampingRatio，模态包含 poleKey/frequencyHz/dampingRatio/staticCompliance。m/c/k、参与系数、曲线和复核依据从保存数据重建，不运行优化；不接受额外写入的质量字段。工作结果及命名版本都支持此字段，低于 v34 时拒绝非空值。旧工程另存升级。算法与归一化见[实模态动力学拟合](../algorithms/real-modal-dynamics.md)。

v33：单响应扫描 Options 增加可选 method（缺省 Lscf，VectorFitting 对应独立算法标识）；VF 每阶保存 vectorFitting 数值诊断，不能伪装为 LSCF 或省略诊断。新增扩大频率搜索的精修算法标识，频率允许相对初值 ±20%，仍受相邻初值中点和频段约束；旧 v1 保持 ±5%。方法与精修保留于命名版本，重开不重新识别。旧版本号不能携带这些新结果。

0.63 新增可选 `workbench.liveImpact`：`enabled`、`targetCount`、`segmentLength`、`threshold`、`preTrigger`、`tailLimit`、`preLimit`。除 enabled 外均为最多 128 字符、不含控制字符的参数草稿；允许保留未完成输入，开始采集前解析并验证。默认未编辑设置可省略该字段，低于 v32 的工程拒绝携带非空 liveImpact。实时候选决定与自动 H1 使用既有 frequencyDrafts 结构，重开不启动硬件或重新计算。旧工程另存升级，信号原始格式不变。

0.60 在工作结果与单响应历史快照的 `advancedModal` 新增 `refinementAdopted` 布尔值。缺省为 false，不能因存在 `refinement` 自动推断为 true；低于 v31 时拒绝 true。true 必须有精修、停止状态 Converged 且每个复核项都不是 NeedsReview；读取时按保存数据重建复核再校验，不重新拟合。普通 FRF 的 NoiseUnavailable 或 AssumptionsUnconfirmed 不冒称统计通过，但允许人工采用。新精修/新重构/新扫描重置采用，取消失败保持；仅候选评估与续扫保持原结果的采用状态。

以下为历史版本演进，所述直接保存兼容性对应当时版本。实现位于 `Storage/Projects/ProjectStore.cs` 及扩展文件，快照模型为 `Core/Models/ModalProject.cs`。

0.56 的链内一致性代表属于显式勾选辅助，只在重构成功后按已有字段保存实际选择的极点及留数；不增加自动重选开关，重开不运行代表选择。跨阶波动图与代表建议由原扫描派生，不新增字段。0.54、0.55 的 v30 仍可直接打开保存。

0.55 未增加序列化字段。诊断由已保存扫描派生；边界续扫保存扩展后的 `maximumOrder`、阶次与逐阶估计，沿用原有候选规则、重构及精修字段。历史 A/B 的折叠、筛选和独立放大图不作为分析结果保存。0.54 的 v30 可直接打开和保存，无需另存升级；0.55 的 v30 数据仍可由 0.54 读取。

0.54 新增单响应历史版本：`analysisVersions[].singleMeasurementId` 与 `polyreference`、`shared` 三者恰有一个非空。单响应版本恰有一个 measurement，ID 必须与该字段相同，必须包含 `advancedModal`；其候选复核、原重构、精修、FRF 与 H1 来源按现有校验恢复，不重新扫描或优化。低于 v30 时拒绝该非空字段；单响应 ID 缺省时仍禁止快照 measurement 携带高级单响应结果。历史快照不允许夹带局部拟合、原始采集记录或嵌套版本。普通测量项的 `advancedModal` 格式不变。

0.52 在每个 `advancedModal` 中新增可选 `refinement`，保存单响应精修参数及噪声来源指纹；复核与曲线确定性重建，不运行优化。v1—27 读取后另存升级，低版本携带单响应精修拒绝。详见[单响应算法与保存](../algorithms/single-response-refinement.md)。

0.51 的精修后质量复核为派生结果，由保存的输入、原重构及精修参数确定性重建，不增加序列化字段、不运行优化，也不改变扫描推荐。命名版本同样适用；与 0.50 保持 v27 数据兼容。候选链的折叠/展开和当前表格焦点不作为分析结果保存。

## 容器和版本

工程清单为 UTF-8 JSON 文件，不是 CutPro 的工作空间格式；连续信号原始数据存入旁边的同名 `.data` 文件夹。最多 64 MiB、JSON 深度最多 32；不接受注释、尾逗号、重复属性、未知属性、缺失必填字段或非有限数。字段名区分大小写，采用 camelCase。

旧版根对象包含以下字段；版本 8 将逐项测量字段移入 measurements（见下节），根级对应字段为 null。除兼容旧版的 `acquisition`、`spectral`、`rawVoltage`、`spectralFit` 与 `multiMode` 外，允许为空的字段仍须显式出现：

| 字段 | 内容 |
| --- | --- |
| format | 固定 `modal-testing-project` |
| version | 写入整数 `34`；支持读取 `1`—`34`，未知版本拒绝 |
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

版本 1 不含采集内容，读取为无采集会话；若携带非空 acquisition 则拒绝。版本 1/2 不接受非空 spectral，版本 1/2/3 不接受非空 rawVoltage，版本 1—4 不接受非空 spectralFit，版本 1—5 不接受非空 multiMode，版本 1—6 不接受非空 multiMode.assessment。保存一律写入版本 29；桌面读取版本 1—28 后，保存会进入另存为，禁止覆盖其原路径。0.52.0 及更早程序不支持版本 29。未知转换或拟合算法标识也拒绝加载，以免用不同模型解释旧参数。

## 版本 27 候选复核

`advancedSharedModal.consistency.options.review` 可缺省/null，表示按旧规则解释。非空时必含 `algorithm`（`shared-candidate-local-noise-review-v1`）及布尔 `noiseAssumptionsConfirmed`。后者为 false 使用新严格规则，为 true 使用已确认条件的局部噪声规则。未知算法、缺失字段及 v26 以下携带该非空字段均拒绝，命名版本的共享快照同样检查。

逐候选/逐响应证据和曲线从保存极点、逐阶留数与 H1 来源派生，不重复保存、不重新扫描或拟合。旧结果打开时不会自动切换规则；显式重评才写入新选项。命名版本保留其实际应用的选项，草稿设置与筛选状态不替代已计算结果。详见[候选复核算法](../algorithms/shared-candidate-review.md)。

## 版本 26 参数精修

`advancedSharedModal.refinement` 可缺省/null。存在时保存算法标识、权重方式、噪声条件确认、迭代次数与停止状态、按原候选键对应的精修频率/阻尼、按频响项 ID 对应的逐响应复留数与上下残余项。原扫描与原重构不变。命名版本的共享快照同样支持该字段。

读取严格校验选择、局部参数范围、通道身份和算法；H1 权重从该输入保存的谱密度/分段资料派生，重新求曲线与两种误差但不执行优化，拒绝精修目标比原结果变差的记录。低版本携带非空精修拒绝。H1 质量是派生量，不修改旧 H1 来源序列化或指纹。

## 版本 8 测量集合

新增根字段 `measurements`（1—128 项）和 `selectedMeasurementId`（必须匹配其中一项）。数组顺序保留；每项含必填 `id`、`name`、`response`、`excitation`、`frf`、`fit`、`view`、`acquisition`、`spectral`、`spectralFit`、`multiMode`，后七项的数据结构与历史版本相同，可 null。

`id` 为非空且唯一 GUID，`name` 为最多 80 字的单行非空名称，忽略大小写后仍须唯一。两个测点对象都含 `code`（最多 80 字，可空字符串表示未设置）、`direction`（Unknown/PositiveX/NegativeX/PositiveY/NegativeY/PositiveZ/NegativeZ）和 `xMetres/yMetres/zMetres`（三个有限数值或全部 null）。方向缺省时为 Unknown，坐标缺省时为 null。坐标使用工程共同笛卡尔坐标系，不自动根据方向翻转曲线。

根级 `frf/fit/view/acquisition/spectral/spectralFit/multiMode` 必须为 null；根级 `cmp/selectedModeNumber/rawVoltage` 保持工程公共数据。拒绝根级和集合内同时携带测量数据、重复身份/名称、无效选中项以及任何非选中项中的损坏结果。版本 1—7 不接受非空集合字段；旧工程按原规则读取后迁移为一个几何未设置的测量项。下一次保存使用当前格式 29。

限制为每项最多 100 条原始敲击、100 万双通道点，同时整个工程受 64 MiB 总限额约束。并非每项可以分别写到 64 MiB。所有已保存结果保持原数值，不在迁移时重算。实现和状态切换见[测量集合架构](../architecture/measurements.md)。

## 数据定义

`frf`：`source` 保存来源文字，`unit` 为支持的单位符号，`unitOrigin` 为 `FileHeader` 或 `UserSelection`；`samples` 是 `{frequencyHz, real, imaginary}` 对象数组，数值为**原文件单位下的值**，2—200000 点。重新打开时按保留的单位换算到 SI，避免再次缩放已经归一化的数据。

`cmp`：`source`、`unit`（METRIC / IMPERIAL）、`unitOrigin`、`locations`、`modes`。每阶包含 `frequencyHz`、`dampingRatio`、`mass`、`stiffness`、`shape`。质量和刚度同时为数值或同时 null；带符号数值、原始测点位置和系数保留。使用原单位存储，重开时计算 SI 值。最多 10000 阶、10000 点及 200000 个振型系数。

`fit`：`algorithm` 固定 `isolated-receptance-v1`，另存 `minimumHz`、`maximumHz`、`frequencyHz`、`dampingRatio`、`compliance`、`backgroundReal`、`backgroundImaginary`、`relativeError`、`variationError`、`samples`、`warnings`。柔度、背景和重构响应为 m/N；误差和阻尼保存比值，不保存百分数。拟合点数 12—20000，每点须与输入频段中的实际频率一一对应。重开后拟合结果绑定到同一份恢复的 FRF，残差重新由输入减重构计算。

`view` 包含 `minimumHz`、`maximumHz` 和 `curve`（Magnitude / Phase / Real / Imaginary），须位于 FRF 范围内且包含至少两个点。显示频段可以不同于结果的拟合频段；两者分别保存。文本框中尚未应用的编辑、鼠标缩放/拖动、当前页签不保存。

`acquisition` 包含 `settings`、`records`。设置字段为 `sampleRateHz`、`sampleCount`、`preTriggerSamples`、`triggerNewtons`、`force`、`response`；每个通道含 `name`、`point`、`direction`、`quantity`（Force / Acceleration）、`voltsPerUnit`（V/SI）、`rangeVolts`（正量程端点）。设置约束见[采集架构](../architecture/acquisition.md)。

每条记录含 `id`（非空且会话内唯一 GUID）、`capturedUtc`、`origin`（Simulation / Replay）、`source`、本条 `settings`、`startSample`（原流内起始序号）、`samples`（`{forceVolts,responseVolts}` 原始双通道电压数组）、`decision`（Pending / Accepted / Rejected）、`reason`。拒绝原因非空且不超过 500 字符，其他状态原因须为空。点数须等于本条设置，触发前一采样低于阈值且触发点达到阈值，数值有限且不超过对应电压量程。质量提示、SI 显示和触发序号在重开时由原始记录计算，不保存冗余结果；来源说明不影响回放算法。

最多 100 条原始记录、合计 100 万个双通道点，独立受全文件 64 MiB 上限约束。采集当前选中行、模拟场景及运行状态不保存；重开默认选择最后一条。该敲击集合仍只支持模拟/回放来源；硬件未标定电压单独存入 rawVoltage，不冒充已标定敲击。

上述模态、FRF/CMP 与敲击数据数组直接包含在工程中；连续信号见版本 13 一节。`source` 仅作溯源展示，读取工程时不会访问这个路径；移动工程或移除原始 FRF/CMP 不影响重开。每个测量项保存一份 FRF、最多一个导入 FRF 局部拟合、敲击记录、一组平均谱、最多一个敲击拟合及一份联合结果；整个工程保留一份独立 CMP，没有自动 FRF/CMP 配对。

## 读写和异常

读取完成 JSON、单位、数值、点数及关联关系校验后，界面才一次替换当前工程。读取失败或取消保留当前数据、工程路径和未保存状态。模态保存结果按记录恢复，不自动重新识别或宣称获得新的精度验证；重新拟合必须显式启动。连续信号重开按保存参数复算活动记录的上次分析。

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

版本 1—11 拒绝超过两项的非空配置及非空 `inputChannel`。0.30.0 当时写 v12，0.29.0 及更早程序不支持 v12；当前写 v15，旧版另存并保留原文件。版本 12 未包含连续信号记录与分析集合，版本 13 的归档规则见下节；设备可用性在开始采集前核对，读取工程不访问硬件。


## 版本 13 连续信号归档

新增可空/可缺省根字段 `signals`，版本 1—12 不接受非空值。无信号的模态工程仍是一个 JSON 文件。非空时包含 `activeId`（可 null，否则必须属于清单）与 `records`（0—128 项）。记录身份和路径不得重复。

每项包含 `record`、`sha256`、`name` 和可空 `analysis`：

- `record` 复用本机工作区的 `SignalRecentRecord` 元数据：记录 ID、样本数、实际采样率、结束状态、UTC 开始时间、来源、备注、全部通道草稿与命名区段/频段设置。格式含义见 [signal-workspace.md](signal-workspace.md)。草稿可保留尚未填完的输入，不把无效草稿当作已计算结果。
- `record.path` 在内存中为绝对路径；JSON 内必须为工程目录下的相对 `.mtsignal` 路径。拒绝绝对路径、空路径分量、`.`/`..`、冒号及目录/文件链接。保存到 `名称.mtproj` 时归档在 `名称.data/原名片段-记录ID.mtsignal`；名称片段截取并替换文件名非法字符。移动目录树后无需依赖原机器的路径。
- `sha256` 为整个原始文件的 SHA-256，落盘清单每项必填 64 位十六进制串；写入采用大写。与原始文件内的数据块校验共同使用。`name` 保存原显示文件名（最多 256 字符，不含控制字符），显示时不必使用带 ID 的归档文件名。
- `analysis` 存在时包含 `algorithm = signal-fft-welch-v1` 与完整 `SignalAnalysisOptions`，包括所选通道、样本起点/长度、FFT 点数、重叠、窗口、去均值及所有通道换算。严格核对参数和草稿一致性、通道数与边界。它记录上次成功分析的来源和参数，不保存冗余频谱数组；重开后复算活动记录，其余记录显式打开时复算。

区段集合保存定义、备注、勾选、参考与频段，不缓存区段比较结果；打开工程后按保存参数重新计算。采集时配置仍在原始文件头中，当前待采集配置仍在根字段 `signalSetup` 中；它们独立于后处理换算。

### 归档事务与异常

写入持有工程路径旁的 `.lock` 独占句柄，阻止同路径并发保存；空锁文件可保留，进程释放句柄后不再占用。此锁防止同时写入，不提供多窗口编辑的合并或过期版本检测。

先逐条完整校验源记录及摘要，再处理数据副本，最后提交 JSON。已有一致副本复用，不重写样本；同名但内容不同则拒绝覆盖。新副本先写独占临时文件，计算复制摘要、刷新并验证，再更名；每份副本复制前检查可用空间，预留 256 MiB。新的工程 JSON 按已有同目录原子替换规则提交。取消或失败会清理本次新创建的副本，保留旧工程、旧归档和原始输入；可能留下空目录或空锁文件。

“另存为”复制所需的全部原始文件到新的同名数据目录，形成独立副本。常规保存不重写已归档文件，但仍需全文件读取校验；大记录的保存/打开不是常数时间，界面提供进度与取消。原始信号的大小不计入 64 MiB JSON 上限；清单、草稿、区段和模态数据仍受该上限约束。

缺失文件允许加载清单并显示定位提示；存在但身份/摘要不符时拒绝打开整个工程并保留当前状态。定位替代文件必须通过身份与全文件摘要校验，随后重新保存归档。保存前存在未定位记录则失败，不提交失效清单；用户可显式移除该引用。移除不删除原始数据或旧归档；当前不自动清理无引用数据，也未提供工程 ZIP 打包向导。

自动测试与实际 WPF 证据见[工程信号归档验收](../requirements/project-signals.md)。


## 版本 14 工程传感器档案

新增可空/可缺省根字段 `signalSensors`，结构为 `{components: [...]}`。最多 512 个分量，使用已有 `SignalSensorSnapshot` 字段：`sensorId/componentId/name/model/serialNumber/component/calibrationRevision/calibration`。同一实物传感器共用 `sensorId`；每个分量有独立且唯一的 `componentId`、灵敏度和标定版本。同一 sensorId 的名称、型号和序列号必须一致；型号、序列号可为空。

`signalSetup.channels[].sensor` 是当前绑定的完整快照，必须与档案中相应分量逐字段一致；可以存在未绑定分量。已绑定传感器但缺失档案、身份重复或快照不一致时拒绝读取。v1—v13 不得夹带非空档案；迁移时仅从旧工程当前通道的已有传感器快照建立档案，不从历史记录推测当前设备。旧版允许同名轴标签，读取保留其不同 componentId，编辑器要求新配置使用可区分的分量名称。

移除通道或解除绑定不删除档案。移动传感器分量保持传感器 ID、分量 ID、标定版本与参数，仅改变当前绑定；来源通道恢复电压。三轴分量共用传感器信息，但各自设置灵敏度；修改某分量的标定只递增它的标定版本，修改轴标签保持分量身份。

档案和当前配置由编辑窗口一起提交，取消窗口不改变工程。任何配置或档案变化递增配置版本；同一窗口内的连续编辑只生成下一个配置版本。工程保存、另存和包含信号的归档复制都保留未绑定档案。原始 `.mtsignal` 格式不变，仍只保存采集时实际使用的通道快照，不携带整个项目档案；已有记录从不回指会变化的当前档案。

## 版本 15 连续 H1 派生测量

每个 measurement 可包含 signalTransfer：algorithm、conversion、fingerprint、source、densities、minimumHz、maximumHz。source 保存 SignalHeader（含真实通道映射与采集快照）、footer、分析选区/FFT/窗/重叠/去均值/完整换算、参考索引 Options.Channel、响应索引、选区样本 SHA-256 与疑似过载计数。densities 保存单边平均自谱及复互谱，H1/相干读取时重新计算，不能用任意结果值绕过校验。

恢复时核对算法与谱指纹，验证物理谱约束及无过载的连续正频段，重建位移/力 FRF，并逐点核对 measurement.frf。0.32.0 及更早程序不支持 v15；v1—v14 仍可打开并另存。旧工程不存在连续 H1 字段时不补造来源。原始文件沿用 v13 归档规则，信号记录格式未改变。完整计算口径见[连续 H1 算法](../algorithms/continuous-h1.md)。

## 版本 16：连续记录敲击复核

`signalTransfer.source.impacts` 可缺省（连续 Welch 模式）；非空时含 settings（触发 N、预触发点数、尾部和触发前比值上限）、responses（共同复核的响应索引）、candidates（绝对触发样本、额外触发数、质量标记、最大质量比值、原始片段 SHA-256、决定及原因）。最多 100 个不重叠候选；异常候选不得接受，谱结果至少有一次接受。

该模式的 algorithm 为 `recorded-impact-ensemble-h1-v1`；固定矩形窗、0 重叠、预触发去均值，平均次数为接受数。谱指纹覆盖全部决定，读取时核对来源范围、标记、指纹、算法与派生 FRF。v15 的无 impacts 来源保留原序列化和指纹；v1—v15 不允许携带非空 impacts，禁止仅改版本号降级。转换公式标识沿用 v15，原始 `.mtsignal` 格式不变。


## v17 输入调理

`signalSetup.channels[].input` 可选，包含 `coupling`（AC/DC）和 `excitationAmps`。非空时验证耦合与电流，IEPE 必须 AC。保存与打开配置不调用硬件；开始采集时由设备能力再次核对支持的电流。此元数据也随 H1 来源的记录头保留，v1—v16 不允许携带新输入设置。旧快照的空 `input` 不序列化，保持既有 H1 指纹。旧工程另存保护继续生效。

## 版本 18：工作位置与频响草稿

根级可选 `workbench` 保存流程选择、页面索引、频响来源、活动草稿记录 ID、逐记录频响草稿及信号图表范围。版本 1—17 不接受此字段；旧工程按原逻辑推断流程，新保存须另存为。

每条草稿保存原始头/点数、准备时选段与标定快照、参考/响应、识别参数文本、复核决定、结果谱密度与来源指纹、频段文本、当前曲线/候选/标签页和图表范围。每个原始记录最多一条草稿，最多 128 条，必须对应工程信号；未完成参数可保存为文本，已有复核/谱结果必须与通道、参数及来源一致。读取重建谱并核验指纹，拒绝混配结果。图表范围必须有限且上下界有序。草稿与已加入频响项相互独立。工程另存为携带完整草稿；原始 `.mtsignal` 内容和格式不变。

## 版本 19：背景诊断基线

可选 `workbench.background` 保存 `minimumHz`、`maximumHz` 及可选 `reference`（`recordId` 和 `SignalAnalysisOptions`）。引用必须对应工程归档记录，通道数量及选段参数须有效；缺失字段表示没有基线，旧版工程不能携带此字段。基线计算结果不序列化，重新载入时校验原始文件并按保存参数复算。

## 版本 20 高级识别

每个 measurement 可含 `advancedModal`：算法 `lscf-real-z-lsfd-v1`、源 FRF 指纹、`options`（分析频段、最小/最大模型阶次、频率/阻尼相对容差、连续稳定次数）、完整 `orders` 扫描，以及已提交的 `residues`、`upperResidual`、`lowerResidual`。

每个阶次保存有效秩、排除根数量、失败原因、正频率极点。每个极点保存阶次/索引、频率/阻尼、稳定类别、相邻阶次索引、相对变化和连续次数。加载重新验证匹配的一对一性与判据，拒绝来源或比较证据不一致；从留数和极点重构曲线，不重新识别。旧版本不能携带非空高级结果。

频响草稿的 `chartTab` 扩展为 0—3（H1、相干、力谱、响应谱）；沿用原有起止频率保存用户选区。只读来源由归档的实际选频范围生成。力/响应 PSD 从已保存自谱重建，不重复存储。

## 版本 21 共享极点扫描

可选根字段 `advancedSharedModal` 与原有 `sharedModal`、逐项 `advancedModal` 独立。保存算法 `simo-lscf-equal-channel-lsfd-v1`、参考确认、参与测量 ID 顺序、输入指纹、扫描设置、公共阶次/极点/比较证据及逐响应留数、上下残余项。归一化规则由算法版本固定。

指纹覆盖算法、选段与扫描设置、参与测点定义、完整来源频响及单位。载入先检查 2—32 个不同 ID、引用存在、通道顺序、网格及来源，再重建每响应的只读结果；不重新求解。各响应必须使用完全相同的扫描和所选极点。曲线、残差、组误差和相对复分量从保存参数求值，不另存可漂移副本。v1—20 拒绝携带非空新字段。

## 版本 22 响应一致性证据

`advancedSharedModal.consistency` 可为 null；旧共享扫描没有该字段，不自动计算或标记通过。非空时保存算法 `equal-channel-complex-mac-lsfd-v1`、MAC/误差阈值、全部扫描阶次对应的逐响应留数/U/L 或失败原因。输入指纹仍绑定原扫描及参与频响；载入要求阶次完整、通道 ID 顺序一致、成功阶次包含该阶全部极点留数、参数有限。v1—21 不接受非空 consistency。

MAC、有效响应数、逐阶最大相对误差、联合连续次数和已选成对诊断都由保存参数求值，不重复存储这些派生状态。载入不进行数值拟合；显式补算才修改结果。工程另存为复制信号记录时仍保留此证据。


## v23：频响矩阵与 CMIF

根级可选 `cmif` 保存算法标识、参与 measurementIds、范围、条件确认、inputFingerprint 及逐频率降序 singularValues。按规范化自由度排序的矩阵输入重新校验完整性、网格、单位、测点和来源指纹后恢复结果；不重新 SVD。每行奇异值数量为 min(响应数,参考数)，值须有限非负且降序。频率行由已保存频响及范围确定，不重复存储。指纹是来源一致性检查，不是结果的密码学真实性证明。

v1—22 不得携带非空 cmif。旧文件仍可读，桌面升级需另存；工程数据归档、另存复制及输入失效处理均保留/校验 CMIF。CSV 不作为工程输入。

## v24：多参考 pLSCF 扫描与重构

根级可选 `polyreference` 保存算法 `plscf-right-matrix-real-z-v1`、规范行优先 measurementIds、实际范围、条件确认、输入指纹、完整扫描选项、参考列奇异值比及 orders。每个次数保留伴随维度、有效秩、方程误差/失败原因，以及极点频率、阻尼、单位长度复参与向量、特征对残差、重复簇标识和前次比较依据。

`reconstruction` 可为空；非空时保存已提交 selectedKeys、按响应行×所选极点排列的复 components，以及逐格实数上下残余项。复数用 `{ real, imaginary }` 显式表示。读取先验证矩阵身份/顺序/指纹、次数完整性，再核对一对一前次比较、重复簇、稳定次数、候选选择和分量尺寸；重构曲线与逐格误差从保存参数求值，不重新扫描或拟合。未提交的候选勾选和参数文字不写入此结果。

v1—23 不得携带非空 polyreference。工程归档另存保留结果；源频响或定义更改会清除失效结果。指纹和证据校验用于一致性保护，不是密码学真实性证明；数值有效不等于实验正确。

## v25：命名分析版本

根字段 `analysisVersions` 可缺省或为空；每项包含 id、name、createdUtc、独立 measurements，以及恰好一种 polyreference 或 shared 高级共同结果。输入只含测点身份、完整 FRF、显示范围与 H1 来源快照，不包含其他测量拟合、采集记录或嵌套版本。导出时去除无关默认谱设置。沿用各算法标识/指纹/稳定依据和重构校验，读取不重新拟合。

名称为 1—80 字非空单行，大小写不敏感唯一；ID 唯一，时间为 UTC。最多 20 份、合计 100 万个输入频点，并继续受工程 64 MiB 限制。源变化/删除不修改历史输入；归档另存保留版本。v1—24 拒绝非空 analysisVersions。

比较输入标识覆盖规范 ID 顺序的测点定义、单位/来源/完整复频响及 H1 来源指纹，与计算频段独立。差值须输入标识一致，逐格误差差值还要求频段相同。人工指定候选对不证明物理同一性。载入工作副本要求当前输入仍一致，并将保存参数绑定到当前 FRF，不替换频响或重算。

## 0.48 的派生组证据

工程仍为 v25；重复组使用已保存的 pLSCF 极点、参与向量与扫描阈值求值，未新增需要重新拟合的数据。组算法标识随扫描 CSV 输出。命名版本科学输入标识 v2 不包含频响项显示名称；载入工作副本在严格核对科学输入后重建名称相关的工作结果指纹，普通工程读取仍维持完整指纹检查。旧快照名称不被修改。
