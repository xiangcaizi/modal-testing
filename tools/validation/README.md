# 数值验证工具

0.74：`--common-current` 在隔离 WPF 窗口检查共同模态三步操作、两类精修当前结果、三档尺寸、频响选择、详情展开、导出和保存重开。完整数值一致性由 `CommonCurrentWorkflowTests` 验证，含导出留数独立重建全部通道及旧工程保护。

0.69：`--single-refinement-ui` 增加中文 CSV 默认、从导出直接定位动力学参数、重开后顶部导出优先选择实模态、归一化质量表头验证。`--dynamics-export` 同步生成独立中文参数表；ZIP 保持英文程序文件并增加两份中文表。验证中文数值等同英文、空质量保留原因、不同归一化明确命名。

0.68：`--dynamics-export <已保存工程.mtproj> --fit-real` 在副本中计算传递频响实模态，保存独立结果工程及三类模型包，核对原工程 SHA-256 不变。`--single-refinement-ui` 增加归一化选择、正负参与系数、参数/幅相图、重开、实模态导出，并生成已知 2/3.5 kg 的同点反向参考力模型包。所有这些检查不访问硬件。解压实模态包后运行 Python/MATLAB 示例，还会比较 m/c/k+参与系数与极点模型。

0.67：`--dynamics-export <已保存工程.mtproj>` 只读导出当前项的原识别/本次精修模型包，核对系数重构与源文件哈希不变，不调用硬件。`--single-refinement-ui` 增加未通过精修可输出、显式结果切换、内容选择非空和 760×600 底部导出按钮可见性检查。解压包后可分别运行 `python reconstruct.py` 和 MATLAB `reconstruct_model` 复核导出曲线。

`--measurement-workflow` 检查 0.64 单次测量界面：三档窗口的频响绘图区和下一步按钮、自动计算后的选频可用性、当前响应传递、工程重开标签、日常页面撤下的比较入口与 WPF 绑定错误。使用隔离工作区和离线采集替身，不操作 NI 或用户窗口；截图与报告在 `artifacts/validation/measurement-workflow/<时间>/`。另用 `--advanced-modal` 验证识别、选择、计算和保存；`--live-impacts` 验证逐击操作与自动 H1。以下旧版 UI 验证中的历史比较入口已退出常规界面，旧数据与数值测试仍保留。

`--iepe-diagnostics-ui` 使用离线替身验证 IEPE 检查的正常、开路、短路、未知、取消及紧凑窗口布局。`--iepe-hardware-check <已保存实测记录>` 是显式实机入口：运行前必须确认采集已停止且接线仍匹配记录；核对设备序列号后按保存设置短暂供电检查，结束关闭 IEPE，不复位设备、不写信号文件。硬件结果保存在 `artifacts/hardware/iepe-diagnostics/`。见[范围和实机证据](../../docs/requirements/iepe-diagnostics.md)。

`--single-duplicates-ui` 检查 0.61 疑似重复复核：实际入口与按钮、三种保留方案、三档窗口、局部曲线与误差表、只改草稿、恢复、原精修采用状态与命名版本、重构后保存重开、空结果与失效状态。使用隔离工程、离屏 WPF 和测试专用断链样例，不访问 NI 或用户工程。见[验收与证据](../../docs/requirements/single-duplicate-review.md)。

`--candidate-gap-study <VF 完整报告路径>` 重放上轮 371 组原极点/建议/误差，并运行 64 组新结构和噪声输入，比较三方法、两判据应用单缺口候选子集筛选前后。要求工作区干净、方案先提交、旧报告和生产/既有研究源码哈希一致。输出到 `artifacts/validation/candidate-gap-study/<时间>/`；`python tools/validation/summarize_candidate_gap.py <report.json>` 独立核对配对、链/伙伴保护、子集和累计残差护栏，并复算全部有模型的训练/独立误差。四例重复计数消除，但独立误差准入条件未通过。见[固定方案](../../docs/algorithms/candidate-gap-study-protocol.md)及[结果与边界](../../docs/algorithms/candidate-gap-study.md)。

`--vector-fit-study <重复记录研究完整报告路径>` 运行冻结的经典 VF 三方法比较：240 组已知回归、128 组新验证、三组旧退步反例，各含独立评价记录。要求 Git 干净、旧报告哈希一致，逐例核对旧生产结果，输出 `artifacts/validation/vector-fit-study/<时间>/`。`python tools/validation/summarize_vector_fit.py <report.json>` 独立复算配对、阶段、全部已生成重构误差及每阶保留迭代的训练目标，生成汇总、退步、失败与秩记录。运行前方案、工具和脚本均需先提交；本轮误选增加，未接入产品。见[冻结方案与命令](../../docs/algorithms/vector-fit-study-protocol.md)及[完整结果](../../docs/algorithms/vector-fit-study.md)。

0.60 扩展 `--single-refinement-ui` 验证明确采用/撤销、采用状态重开、需复核禁用与三档窗口布局；固定种子 638003 的有限敲击触边反例进入 Numerics 回归。验收见[精修采用](../../docs/requirements/refinement-adoption.md)。

`--repeatability-study` 运行已固定的 20 条件 × 12 次独立重复记录诊断，包括连续 H1、有限敲击、纯噪声和相干干扰。每次另有独立评价记录；记录两种判据下的选择、重构、精修、数值停止和失败。要求 Git 工作区干净，输出到 `artifacts/validation/repeatability-study/<时间>/`。用 `python tools/validation/summarize_repeatability.py <report.json>` 独立核对配对、歧义、完整分母、样本标准差与源码哈希；`--self-test` 检查汇总公式。见[固定方案](../../docs/algorithms/repeatability-study-protocol.md)和[结果与边界](../../docs/algorithms/repeatability-study.md)。它不是产品仿真或置信区间功能。

0.59 扩展 `--single-candidates-ui` 验证当前判据、判断/勾选/提交状态分离、只读对照及小窗口操作可达性；扩展 `--modal-input-ui` 验证频段、分辨率和 H1 质量区域定位，实际点击下一步按钮并核对候选及结果保持。另复用 `--single-chain-ui` 和 `--shared-candidate-review-ui` 检查统一名称及相关布局。见[候选判断验收](../../docs/requirements/candidate-decisions.md)。

`--single-policy-audit <弱模态完整报告路径>` 恢复 160 例已有极点并复核 320 组方法结果，核对严格/条件噪声选择不变，独立计算冲突候选的本阶/上一阶比值；同时渲染规则对照窗口的三个尺寸，验证绑定、只读保持、取消与旧扫描状态。输出至 `artifacts/validation/single-policy-audit/<时间>/`，见[审计](../../docs/algorithms/single-policy-audit.md)。

`--weak-mode-study` 对两类已知弱模态及纯噪声/相干干扰对照运行 160 例受控输入诊断：固定单段噪声，比较降噪、增加平均数、同时间/同平均数下加长分段。扫描和推荐规则不变；真值邻域图只诊断候选波动与匹配机会，不进入产品。输出 `artifacts/validation/weak-mode-study/<时间>/`，用 `python tools/validation/summarize_weak_mode.py <report.json>` 生成条件对照、轨迹、退步及异常汇总。见[运行前方案](../../docs/algorithms/weak-mode-diagnosis-protocol.md)与[结果及复现](../../docs/algorithms/weak-mode-diagnosis.md)。

`--iterated-scan-study` 运行分母迭代扫描的 302 例三方法对照：既有 238 例全部转为回归，另设 64 例新验证；包含低/高频弱模态、原频响目标、逐次秩与分母保护记录。输出至 `artifacts/validation/iterated-scan-study/<时间>/`，用 `python tools/validation/summarize_iterated_scan.py <report.json>` 汇总两组方法对照、各结构/域、独立重构、退步和数值异常。仅用于离线研究，本轮接入条件未通过；见[预先固定的方案](../../docs/algorithms/iterated-lscf-study-protocol.md)及[结果与复现](../../docs/algorithms/iterated-lscf-study.md)。

`--weighted-scan-study` 运行单响应 LSCF 固定逆噪声权重的 238 例研究：120 例既有回归、64 例新开发、48 例新验证和 6 例有限敲击；两种方法共享输入、阶次、推荐与重构。输出至 `artifacts/validation/weighted-scan-study/<时间>/`，再用 `python tools/validation/summarize_weighted_scan.py <report.json>` 生成汇总和退步清单。研究实现仅供测试/工具，未进入产品；本轮接入判定未通过。见[冻结协议](../../docs/algorithms/weighted-lscf-study-protocol.md)和[结果及复现方法](../../docs/algorithms/weighted-lscf-study.md)。

0.57 新增 `--modal-input-ui`，验证输入诊断、修正入口、三个窗口尺寸及版本输入对照，输出 `artifacts/validation/modal-input-ui/<时间>/`。测试记录与窗口隔离，无硬件调用。计算边界见[本轮验收](../../docs/requirements/modal-input-diagnosis.md)。

0.56.0 增加 `--single-representatives`：120 例不同结构的频域协方差/独立周期时域 H1，对比默认与链内一致性代表。72 例开发组、48 例保留组同时改变结构、种子与噪声；一对一真值匹配后分别记录共同/增加/丢失模态，仅对共同部分比较参数。使用 `python tools/validation/summarize_single_representatives.py <report.json>` 输出汇总、退步及失败阶段。原 `--single-candidates` 与 holdout 同时补充共同模态口径。

`--single-chain-ui` 检查跨阶对照窗口的三个尺寸、行选择与曲线/标记同步、单链勾选、保留原重构、替代策略及重构后保存重开。全部使用隔离工程与离屏 WPF，不操作用户窗口或硬件。见[算法](../../docs/algorithms/single-representatives.md)与[验收](../../docs/requirements/single-representatives.md)。

0.55.0 扩展 `--single-candidates`：在三种既有规则之外，增加生产入口的条件续扫并记录生成/稳定/质量/最终选择阶段；旧极点及估计保持。`--single-candidates-holdout` 使用另外三组种子与噪声水平，生成第二组 45 例报告。真值只用于选择后的离线评价，独立记录不参与拟合。详见[续扫验证](../../docs/algorithms/single-scan-continuation.md)。

`--single-versions-ui` 现在覆盖独立窗口、固定 A/B 选择器、链汇总/全部阶次、完整图表与独立放大快照、当前方法保存限制和续扫后重开；`--single-candidates-ui` 增加诊断展开与宽窄尺寸检查，`--polyreference-ui` 同时回归共同模态的新版历史窗口。所有界面测试使用隔离工作区，不操作用户窗口或硬件。

0.54.0 增加 `--single-versions-ui`：真实离屏 WPF 检查单响应命名版本、规则与精修 A/B 对照、三种窗口尺寸、曲线在两个页面间切换、保存重开/载入副本及两类 CSV。输出 `artifacts/validation/single-versions-ui/<UTC时间>/`，包含报告与截图；不访问硬件或用户工作区。集成测试覆盖历史快照损坏、来源不符、不同频段和逐阶估计不一致等保护。

0.53.0 增加 `--single-candidates`：45 例单响应频域/时域/有限敲击输入，在冻结扫描和逐阶估计上对照旧、严格和噪声规则，记录漏检、误检、频率/阻尼偏差及独立记录误差；`--single-candidates-ui` 检查链折叠、筛选、选中隐藏候选、局部图、草稿和重开。详见[算法与对照](../../docs/algorithms/single-candidate-review.md)。

0.52.0 增加 `--single-refinement`：21 组单响应连续/有限敲击 H1、盲选、精修与独立记录复核，记录全部遗漏、误选和停止原因；`--single-refinement-ui` 检查精修流程、收起设置、小窗口图表及工程重开。详见[算法与验证](../../docs/algorithms/single-response-refinement.md)。

0.45.0 增加 `--polyreference`：独立解析数据验证多参考 pLSCF 频率、阻尼、参与信息和联合 LSFD，六组普通/近邻/重复/噪声/弱模态案例输出完整 JSON；结果位于 `artifacts/validation/polyreference/<UTC时间>/`。不调用硬件，不提供产品仿真入口。`--cmif` 同时检查修改计算频段/勾选项后的待重算提示及小窗口布局。算法边界见[说明](../../docs/algorithms/polyreference-identification.md)。

0.32.0 增加 `--sensor-catalog`：实际 WPF 验证通道总表、错误定位、档案选择、显式移动、移除后复用、三轴分量、宽窄窗口及工程另存重开，输出 `artifacts/validation/sensor-catalog/<UTC时间>/`。见[本轮验收](../../docs/requirements/sensor-catalog.md)。

0.31.0 增加 `--project-signals`：实际 WPF 自动完成多记录归档、带数据另存、复算恢复、新工程隔离、缺失提示、错误文件拒绝与定位重存；输出 `artifacts/validation/project-signals/<UTC时间>/` 的 9 张截图和绑定报告。见[本轮验收](../../docs/requirements/project-signals.md)。

0.30.0 增加 `--signal-multichannel`：实际 WPF 自动完成 1/4/16 路配置、增删重排与传感器绑定、重复输入拒绝、实时录制、四路分组预览及最后一路分析，输出 `artifacts/validation/signal-multichannel/<UTC时间>/` 的 16 张截图与绑定检查报告。使用演示源，不访问硬件或用户草稿；完整数值与版本校验由单元/集成测试补充。见[本轮验收](../../docs/requirements/signal-multichannel.md)。

0.28.0 增加 `--workspace-context`：实际离屏 WPF 在 1200×820、940×680、900×600、760×600 下切换模态与信号页，核对导航容器/上下文栏和同一点的可视命中目标不变；另验证采集时切走仍可停止、忙碌期间不切换测量、两份 FRF 与独立信号结果归属、错误不推动导航、原始文件哈希不变。输出 `artifacts/validation/workspace-context/<UTC时间>/`，最近成功结果由 `latest-run.txt` 指向；不操作用户窗口或 NI。此为可视树布局命中检查，不代替真实鼠标消息与跨屏 DPI 验收。

0.27.0 使用 `--signal-ui` 验证实际 WPF 的四种窗口尺寸、分通道预览、单图/双图切换、参数与导航展开、固定游标及比较操作。每次运行独立保存在 `artifacts/validation/signal-ui/<UTC时间>/`，`latest-run.txt` 指向最近成功结果。使用演示源、隔离草稿，不操作用户窗口或 NI，见[界面验收](../../docs/requirements/signal-ui.md)。

0.26.0 使用 `--signal-soak` 按真实时间运行 1800 秒、102400 Hz、双通道演示录制，生成约 3 GB 原始记录。`--soak-seconds 10` 只用于快速验证工具本身，不算耐久验收；支持 10—3600 秒。实际调用生产 ViewModel、写盘、容量查询、滚动预览和 WPF 绑定，每秒检查预览，约每 10 秒记录文件/内存/句柄/线程；60 秒及每 5 分钟进行一次回收后托管内存观察，结束时检查相对 60 秒基线的增长小于 64 MiB。普通观测不强制回收；该阈值用于本轮回归，并非产品内存保证。

结束时通过“停止并保存”路径完成写入和自动重开，全扫描所有块校验，独立核对双通道首/中/尾各 256 点，再分析最后两个完整秒。每次运行放在 `artifacts/validation/signal-soak/<UTC时间-随机值>/`；包含进度、截图、观察和最终报告，失败写 `failure.json`。`latest-run.txt` 指向最近一次运行；顶层 `report.json` 仅在 ≥30 分钟成功时更新，短运行写 `smoke-report.json`。本测试不调用 NI、不访问用户草稿、不加速生成替代实际持续时间。

```powershell
dotnet build tools/validation/OfflineValidation --artifacts-path artifacts/isolated-build
dotnet artifacts/isolated-build/bin/OfflineValidation/debug/OfflineValidation.dll --signal-soak
```

发布包自检见[构建与交付工具](../packaging/README.md)。`Test-PackageGuards.ps1 -PackageDirectory <包目录>` 在新复制件中验证文件损坏/多余文件拒绝、命令参数错误和已有输出保护，随后恢复复制件并重新跑成功流程；不会修改输入包。报告位于 `artifacts/validation/package-guards/`。

0.25.0 使用 `--signal-bands` 验证频段均方值/RMS/占比/参考变化、参考标签、PSD 缓存复用、无效/无频点/窄频段、零参考、集合重开复算、参数同步与独立图表快照。输出 `artifacts/validation/signal-bands/report.json` 与 14 张实际 WPF 离屏截图，覆盖 1200×820、940×680 主窗口及 900×600 图表内容。使用独立合成数据和隔离工作区，不访问 NI 或真实用户草稿；既有 `--signal-regions` 也按新视图布局复跑。见[频段验收](../../docs/requirements/signal-bands.md)。

0.24.0 使用 `--signal-regions` 验证命名区段添加与选择、RMS/PSD 解析比值、缓存和取消、统计/频谱比较、集合保存重开/定位、多窗口保护和不同记录通道选值。输出 `artifacts/validation/signal-regions/report.json` 与 9 张实际 WPF 截图，含 940×680 布局；另复用或生成约 236 MB 的一小时合成记录，比较四个分散的 2 秒区段。它不是一小时实时采集测试，不接入 NI，也不访问真实用户工作区。

0.23.0 使用 `--signal-capture` 验证保存位置、容量预警/受控停止、探测失败、滚动波形和结束状态，输出 `artifacts/validation/signal-capture/` 下报告与 10 张截图；另有一分钟最高采样率演示源实时节拍写盘和内存观察。见[采集保障验收](../../docs/requirements/signal-capture-health.md)。

0.22.0 使用 `--signal-readings` 验证原始电压质量摘要和定位、谱峰值表绑定、固定游标/差值、键盘输入按钮、940×680 布局及第二实例保护。输出 `artifacts/validation/signal-readings/report.json` 和 9 张实际 WPF 截图，使用隔离工作区与合成数据。

0.21.0 工作区验证使用 `--signal-workspace`，输出至 `artifacts/validation/signal-workspace/`。在隔离目录创建合成记录和工作区，实际 WPF 验证备注绑定、重启恢复、缺失文件、拒绝错误记录、定位后恢复草稿、计算前保存方案及复算，生成 7 张截图和报告；不读写真实用户工作区或操作硬件。

0.20.0 后处理工作台验证使用 `--signal-inspection`，输出至 `artifacts/validation/signal-inspection/`。验证轴事件触发细节读取、实际样本值、选区和计算前预览、错误状态、缩放不改变频谱、读取/计算/导出进度以及取消保留已有输出。复用或生成一小时样本规模的合成记录，记录本机耗时与验证进程峰值工作集，并输出 11 张实际 WPF 截图和 JSON；不操作用户窗口或硬件。

0.19.0 灵敏度换算验证使用 `--signal-calibration`，输出至 `artifacts/validation/signal-calibration/`。用解析电压信号自动验证 N、g、m/s²、PSD 平方缩放、双通道配置、字段错误、下拉框可见标签、v2 方案复算与 v1 电压兼容，以及原文件哈希不变。生成 9 张实际 WPF 截图和带真值核对的 JSON。该流程不接入物理传感器。

0.18.0 连续信号验证使用 `--signals`，结果位于 `artifacts/validation/signals/`。覆盖显式演示录制、手动停止、真实 WPF 绑定、时间段分析、方案复算、CSV 导出、原文件哈希不变和截断尾部恢复。另加速生成一小时/4096 Hz 的双通道解析样本（约 236 MB），检查末段随机读取、完整 Welch 平均及有界绘图。它不是一小时实机耐久测试。截图覆盖 940×680 与 1200×820。

界面检查：构建 `OfflineValidation` 后，运行 `dotnet artifacts/isolated-build/bin/OfflineValidation/debug/OfflineValidation.dll --ui`。该模式离屏渲染真实 WPF 控件，检查所有页面导航、分析来源切换、单/联合拟合、测量切换和保存重开，并记录绑定错误。截图及 JSON 位于 `artifacts/validation/ui-workbench/`，详见[工作台界面](../../docs/architecture/ui-workbench.md)。

第二轮界面检查使用 `--ui-round2`，输出至 `artifacts/validation/ui-round2/`。覆盖采集记录选择与接受/拒绝、谱平均排除拒绝记录、谱数据失效返回提示、模态分析跳转、工程切换后的可见测量名称、振型播放/相位/连线编辑和离页暂停。18 张实际 WPF 截图包含空状态、940×680 / 1200×820、小窗口图表滚动、采集设置与谱数据标签，以及 144 DPI 位图。

0.17.0：`OfflineValidation` 生成 `artifacts/validation/reports/` 的八类 PDF 与 PNG 图表包。使用带 pypdf、pdfplumber、Pillow 的 Python 运行 `check_report_files.py`，并确保 Poppler 的 `pdftoppm` 可用；该检查独立核对来源、参数、警告、页码、边界与图像尺寸，生成全部 PDF 页面的 PNG 和联系表。报告软件本身不依赖这些验证工具。

`generate_modal_fixtures.py` 使用 Python 标准库和独立的质量—弹簧—阻尼公式生成孤立无噪声、带噪声及相邻双模态 FRF，并写入真值和 SHA-256 清单。它不调用生产拟合器，固定随机种子为 20261104。

在仓库根目录执行 `python tools/validation/generate_modal_fixtures.py`。固定样例归档到 [data/fixtures/synthetic](../../data/fixtures/synthetic/README.md)。数值验证由 Numerics.Tests 完成；TRX 等报告写入忽略的 artifacts，不提交生成缓存。原始时域信号、谱分析和更完整的参数比较工具仍待后续扩展。

0.33.0 连续多响应 H1 验证使用 `--signal-transfer`，输出到 `artifacts/validation/signal-transfer/`。以解析三通道原始记录验证通道角色、复数频响/相干、缺口拒绝、双模态共同拟合及另存重开，并渲染宽窄窗口八张截图；不访问真实硬件。数值测试另含非周期含噪信号的独立直接 DFT 对照。

敲击自动识别与复核：`dotnet run --project tools/validation/OfflineValidation/OfflineValidation.csproj --configuration Release --artifacts-path artifacts/isolated-build -- --signal-impacts`。真实离屏 WPF，验证 120 Hz 解析敲击、人工排除保留、宽窄界面、重开及原始 SHA-256 不变，输出至 `artifacts/validation/signal-impacts/`。
