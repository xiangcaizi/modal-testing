# 开发环境与工作方式

0.79.20：`RebuildSignalSpectrum` 在同一 `SignalResult` 切换显示类型时保留固定频谱读数的实际频点编号，复用 `SignalReadings.SpectrumValue` 读取新谱值；新图建立后统一刷新 A／B 标记、单位和差值。发布新结果、输入失效和显式清除仍先清空读数。频率输入草稿、时域读数、横轴视野、计算结果与 CSV 不变；游标仍仅为会话状态，不增加保存格式字段。

`SignalCursorSpectrumSwitchWorkflowTests` 新增六项实际 WPF 回归，覆盖三种起始谱型、电压／力标定、解析双频幅值与功率／PSD、空槽、DC／奈奎斯特、忙碌查看、重置、清除、重算、换通道、保存重开及原始文件／CSV 不变。旧版六项均复现游标被清空。两份既有回归由“切换清空”调整为核对新谱值。完整入口：`dotnet test ModalTesting.sln -c Release --artifacts-path artifacts/audit-07920-final -p:UseSharedCompilation=false`；离屏入口 `--signal-spectrum-viewport`、`--single-frf`、`--common-current`、`--user-manual`。只用隔离生成记录，无真实硬件、用户窗口、实测数据或剪贴板。

0.79.19：`ModalComparisonModel.ViewRange` 实现字段级 `INotifyDataErrorInfo`，与原查看范围解析共享有限数值规则；`ModalComparisonWindow` 复用 `ValidatedNumericInput`。只标记错误的端点，合法端点之间的顺序错误同时标记；重置、换输入或清空时同步更新。输入文本、求解器、当前结果、数值导出与工程格式不变。

`ModalViewRangeFeedbackWorkflowTests` 十项覆盖单条／共同局部结果、高级原重构、复数／实模态精修与矩阵结果，检查实际 WPF 字段、工具提示和辅助说明、忙碌状态、结果切换、保存重开、移除精修和不变 CSV。全套命令 `dotnet test ModalTesting.sln -c Release --artifacts-path artifacts/audit-07919-final -p:UseSharedCompilation=false`；离屏界面入口 `--single-frf`、`--common-current`、`--user-manual`。只用隔离生成工程，不操作真实设备、用户窗口、实测数据或系统剪贴板。

0.79.18：候选跨阶窗口的频率／阻尼图使用 `ModalCandidateSelection.ConfigureOrderTrendTracker`，LSCF 与 VF 共用实际候选读数，主稳定图与共同模态仍沿用同一类中的原读数规则。参数纵轴复用 `ModalPlotAxis`，曲线复用 `ViewportLineSeries`；局部曲线和跨阶变化各提供仅作用于当前图的重置。不修改求解、候选配对、勾选、重构、精修或导出数值。

新增 `ChainTrendReadoutWorkflowTests` 八项，旧版复现未扫描阶次插值、当前候选缺少量与单位、窄范围刻度重复和缺少重置入口。覆盖 LSCF/VF、实际候选值、两张图重置、忙碌只读状态、保存重开和参数／稳定图 CSV 不变。完整命令 `dotnet test ModalTesting.sln -c Release --artifacts-path artifacts/audit-07918-final -p:UseSharedCompilation=false`。离屏入口 `--chain-trend`、`--single-frf`、`--common-current`、`--user-manual`。仅使用隔离生成工程、硬件替身与离屏窗口，不操作真实设备、用户窗口、实测数据或剪贴板。

0.79.17：区段频谱复用 `FrequencyPlotViewport` 和 `ViewportLineSeries`。缓存结果身份相同时，仅切换谱型保留频率范围；重新计算、换勾选项或清空时重新建立视野。独立窗口复制当前横纵轴范围和游标格式，重置保持窗口独立。关闭记录时解除旧坐标事件。所有操作均不改 FFT、Welch、PSD 积分或导出数值。

`RegionSpectrumViewWorkflowTests` 新增 10 项：旧版 6 项视野保持断言失败，另一次极深缩放绘制出现超时并取消；修复后检查三种谱型、两处曲线像素、实际频点与单位、重置、忙碌只读状态、缓存身份、集合重开、CSV 和原始文件哈希。全套命令 `dotnet test ModalTesting.sln -c Release --artifacts-path artifacts/audit-07917-final -p:UseSharedCompilation=false`。离屏入口 `--region-spectrum`、`--single-frf`、`--common-current`、`--user-manual`；全部使用隔离生成数据、硬件替身和离屏窗口，不操作实机、用户窗口、实测文件或系统剪贴板。

0.79.16：`ModalCandidateSelection.ConfigureTracker` 共用于 LSCF/VF、共享极点、矩阵 pLSCF 的基础候选、已选入标记、推荐标记与稳定链。链禁用插值，pLSCF 保留“多项式次数”，重复组显示“组中心频率”。横轴复用 `ModalPlotAxis`。不改扫描算法、极点配对、选择与重构判据、工程格式或导出字段。

`StabilityReadoutWorkflowTests` 新增 10 项回归：5 条链的未扫描阶次与 5 种标记的读数标注先在旧代码失败；修复后检查实际候选与组中心、窄频段刻度、只读状态、参数/扫描 CSV 与保存重开。完整检查：`dotnet test ModalTesting.sln -c Release --artifacts-path artifacts/audit-07916 -p:UseSharedCompilation=false`；离屏入口 `--stability-readouts`、`--modal-selection-ui`、`--single-frf`、`--common-current`、`--user-manual`。单条与共同原重构/精修/移除等流程继续覆盖，全部使用隔离生成工程、硬件替身和离屏窗口。证据见 `docs/algorithms/evidence/stability-readouts-07916.json`。

0.79.15：CMIF 单参考／多参考共用已有 `ModalPlotAxis`、`ViewportLineSeries` 和 `ModalResultPlots.ConfigureTracker`。横轴绑定已计算频率行首末值，新增纯查看操作 `ResetCmifZoomCommand` 和全段不可绘制说明，不修改 SVD、指纹、格式或导出。说明见 `docs/user-guide/cmif.md`。

`CmifReadoutWorkflowTests` 新增 6 项回归：修改前 2 项真实频点断言、4 项空／部分零频段断言失败；独立核对矩阵 Frobenius 范数与奇异值平方和及 CSV，覆盖保存重开、待重算和忙碌状态下重置、清除结果。完整检查 `dotnet test ModalTesting.sln -c Release --artifacts-path artifacts/audit-07915 -p:UseSharedCompilation=false`。离屏入口 `OfflineValidation --cmif`、`--single-frf`、`--common-current`、`--user-manual`；CMIF 在真实面板展开后检查宽窄布局、每条曲线的读数及空图说明。证据见 `docs/algorithms/evidence/cmif-readouts-07915.json`。不使用真实设备、用户窗口、实测数据或剪贴板。

0.79.14：单条与共同精修局部复核共用 `ModalResultPlots.RefinementReview`，统一 `ViewportLineSeries`、`ModalPlotAxis`、真实频点游标和曲线名称。残差仍是复数频响之差的幅值；零值保留对数绘图缺口，缺失噪声不补零，不改变计算与导出。

`RefinementReviewPlotWorkflowTests` 新增 4 项回归，修改前均复现插值读数；覆盖单条／共同、有／无噪声依据、全部模态和响应，独立计算局部相对误差与残差／噪声 RMS，核对绘图逐点值、保存重开、CSV 与移除精修。完整回归：`dotnet test ModalTesting.sln -c Release --artifacts-path artifacts/audit-07914 -p:UseSharedCompilation=false`。界面入口 `OfflineValidation --single-refinement-ui`、`--shared-refinement-ui`、`--single-frf`、`--common-current`、`--user-manual`；局部复核在真实页面中展开，并检查宽窄布局下每条线的游标可见性。证据见 `docs/algorithms/evidence/refinement-readouts-07914.json`。全部使用隔离生成数据，不调用真实设备、用户窗口、实测文件或系统剪贴板。

0.79.13：`SignalInspection` 可见区间刷新和 `AnalysisInputPlot` 复用 `ViewportLineSeries`，修复刷新后退回旧绘制方式的问题。单条／共同候选局部曲线、单条残差／噪声及同链副本使用 `ModalResultPlots.ConfigureTracker`；副本保留线宽、游标格式与真实频点策略，线性轴复用 `ModalPlotAxis`。对数轴、判据、计算、源点和导出语义保持不变。

`DiagnosticPlotReadoutWorkflowTests` 新增 8 项回归，检查深度缩放的实际像素、真实频点、单位、刻度、保存重开和 CSV 一致。修改前 7 项直接复现断言失败，另 1 项超时；修复后 8 项通过。完整回归：`dotnet test ModalTesting.sln -c Release --artifacts-path artifacts/audit-07913 -p:UseSharedCompilation=false`；界面检查 `OfflineValidation --diagnostic-readouts`、`--single-candidates-ui`、`--shared-candidate-review-ui`、`--single-frf`、`--common-current`、`--user-manual`。证据见 `docs/algorithms/evidence/diagnostic-readouts-07913.json`。仅使用隔离生成数据、离屏窗口和硬件替身，不操作用户窗口、实测文件、设备或系统剪贴板。

`SingleCandidateUiValidation` 同步适配现有的极点命中重载和模板复选框；仍实际命中稳定图、编辑表格并验证勾选与保存。该脚本此前在反射查找和直接类型转换处中断，不是用户界面的闪退。

0.79.12：H1／相干、信号时域与频谱、敲击预览的线性坐标复用 `ModalPlotAxis`；保留信号统计图原有至少 5 位有效数字。`ViewportLineSeries` 仅裁剪绘制坐标，避免 WPF 在深度放大后漏画大坐标路径，同步覆盖 `ModalResultPlots` 的单条／共同结果图；不改源点、缺口、游标、数据、指纹、选择范围和导出。`SignalAxisPrecisionWorkflowTests` 新增 13 项回归，其中 11 项修改前复现；`ViewportRenderingWorkflowTests` 另加 10 项像素与几何检查。既有图线断言允许 `LineSeries` 派生类，点数与数值断言保留。完整验证：`dotnet test ModalTesting.sln -c Release --artifacts-path artifacts/audit-07912 -p:UseSharedCompilation=false`；界面运行 `OfflineValidation --signal-axis-precision`、`--single-frf`、`--common-current`、`--user-manual`。证据见 `docs/algorithms/evidence/signal-axis-07912.json`。全部使用隔离生成数据，不操作用户窗口、硬件或剪贴板。

0.79.11：`SignalQuality.TriggersH1RangeScreen` 共用于质量统计、连续 H1、实时／记录敲击复核，保留原有 0.999 比较。质量结果另存筛查计数和首末位置，原 `OverloadCount` 仍表示达到 100%。CSV 仅追加四行筛查元数据，工程格式、H1 指纹及旧字段语义不变。定位使用首个筛查点，兼容没有新统计的旧内存结果。

新增 `SignalRangeMarginTests` 8 项和 `SignalRangeMarginWorkflowTests` 4 项；旧版隔离检出 4 项提示缺失。运行 `dotnet test ModalTesting.sln -c Release --artifacts-path artifacts/audit-07911 -p:UseSharedCompilation=false`；界面入口 `OfflineValidation --signal-plot-navigation` 检查 9.995 V 的宽窄布局与实际定位，另运行 `--single-frf`、`--common-current`、`--user-manual`。证据见 `docs/algorithms/evidence/range-margin-07911.json`。全部使用隔离生成数据，不操作真实设备、用户窗口、实测文件或系统剪贴板。

0.79.10 的 `SignalTransferEditorModel.Draw` 按实际谱首末频率统一四张图的初始横轴，避免全 NaN 回到默认 0—100 Hz、部分有效点缩短 H1 视野。既有 `FrequencyPlotViewport` 继续负责缩放同步、切换保留与重置。新增 H1／零功率图旁提示；有限零幅值、零相干和缺失值仍按原规则区分，不修改求解、指纹或 CSV。

`TransferEmptyPlotWorkflowTests` 先复现连续／敲击的全零力谱、全零响应谱、全零互谱及部分有效频点八种范围错误，再覆盖四种 H1 形式、定位／重置、草稿恢复、归档／忙碌显示及提示恢复。完整回归：`dotnet test ModalTesting.sln -c Release --artifacts-path artifacts/audit-07910 -p:UseSharedCompilation=false`；界面验证：`OfflineValidation --transfer-empty`、`--single-frf`、`--common-current`、`--user-manual`。证据见 `docs/algorithms/evidence/transfer-empty-07910.json`。全部为隔离生成数据，不操作设备、用户窗口、实测文件或系统剪贴板。

0.79.9 的 `SignalTimePlots.ConfigureTracker` 共用于后处理概览、可见区间波形和敲击预览；游标只读取保留的真实样本，明确记录时间或相对触发时间及单位。`ResetImpactZoom` 仅恢复当前波形的时间和双纵轴，不重新读取、计算、保存或改变复核。按钮绑定已有 `HasImpactWaveform`，在已归档和忙碌状态下仍可调整已有图的视野。

`ImpactWaveformReadoutWorkflowTests` 先复现 4 种插值读数和 4 种缺少重置入口，再覆盖 1024/8192 点、正负增益、响应偏置、单位换算、完整极值、草稿/归档、忙碌、保存重开、CSV 与原始哈希。运行 `dotnet test ModalTesting.sln -c Release --artifacts-path artifacts/audit-0799 -p:UseSharedCompilation=false`；界面入口 `OfflineValidation --impact-readout`、`--single-frf`、`--common-current`、`--user-manual`。仅隔离生成数据，无真实设备、用户窗口、实测文件或系统剪贴板；证据见 `docs/algorithms/evidence/impact-readout-0799.json`。

0.79.8 将 H1 频段统计集中到 `SignalTransferBandStatistics`，`SignalTransferSpectrum.StatisticsForBand` 返回实际频点数量、缺口、可用相干数、最小值与中位数。偶数有效点取中间两值均值；缺失排除而有效零值保留。详情与 `AnalysisReport` 共用统计，报告明确标作“归档 H1 频段统计”，不冒充后续拟合频段；未增加源数据序列化字段、改变 H1 指纹或求解参数。

`ReportFigures.ChartModel` 保留原图构建行为，并对全部不可用的曲线按实际频率数组设置横轴，避免默认 0～100 Hz；相干空图增加不可用说明。回归先复现偶数中位数偏大和报告 0～512 Hz 被误画成 0～100 Hz。运行 `dotnet test ModalTesting.sln -c Release --artifacts-path artifacts/audit-0798 -p:UseSharedCompilation=false`；界面验证 `OfflineValidation --h1-band-statistics`、`--single-frf`、`--common-current`、`--user-manual`。覆盖敲击/连续 Welch、有效零/缺失/奇偶/空区间、保存重开、原始与位移/力报告及不变 CSV；所有验证均用隔离生成数据，不调用设备、实测文件或系统剪贴板。证据见 `docs/algorithms/evidence/h1-band-statistics-0798.json`。

0.79.7 修正 `SignalTransferEditorModel` 四类频谱游标仍在线段中插值的问题，复用 `ModalResultPlots.ConfigureTracker`，与单条/共同模态读取真实频点的行为一致。相位折返用 +179°/−179° 的生成案例复现，修复前会虚构中间 0°。H1 四种形式、相干、力/响应 PSD 均显示具体量与单位；数值计算、指纹、保存格式和导出内容不变。

运行 `dotnet test ModalTesting.sln -c Release --artifacts-path artifacts/audit-0797 -p:UseSharedCompilation=false`；新增四项回归分别覆盖敲击/连续 Welch 的折返读数，以及保存重开、CSV 实虚部等四种形式和谱密度数值对照。界面检查为 `OfflineValidation --h1-tracker`、`--single-frf`、`--common-current`、`--user-manual`。前者使用隔离生成的已归档 H1 工程，在 1200/760 宽度实际渲染 28 张游标截图，并检查文字、单位与裁切。证据见 `docs/algorithms/evidence/h1-tracker-0797.json`。不访问硬件、实测文件或系统剪贴板。

0.79.6 修正单次敲击与单段 Welch 的相干不可用建议，并在相干图旁显示原因；`SignalTransferSource` 的说明方法共用于界面、报告与质量摘要，不增加序列化字段，不改变 H1 指纹和算法编号。H1 处理入口仍强制敲击为矩形窗、无重叠、预触发去均值；本轮未发现该处误用 Hann 的计算问题。

回归包含正负延迟脉冲的复数 H1、直流偏置与单边功率谱；真实 WPF 流程覆盖单次/多次敲击、Welch、保存重开和导出。运行 `dotnet test ModalTesting.sln -c Release --artifacts-path artifacts/audit-0796 -p:UseSharedCompilation=false`，界面检查为 `OfflineValidation --h1-processing`、`--single-frf`、`--common-current`、`--user-manual`。证据见 `docs/algorithms/evidence/h1-processing-0796.json`。全部使用隔离生成案例，不访问硬件、实测数据或系统剪贴板。

0.79.5 的 `CandidateDampingRange` 实现 `INotifyDataErrorInfo`，以原百分比解析规则和 `ModalDampingRange.Validate` 检查输入；任一端改变后通知两端，不改写文本。格式/单端数值错误只归属该字段，顺序错误归属两端。`ValidatedNumericInput` 共用于候选范围和 `ModalBoundsEditor`，保留局部与精修各自的相等边界语义。四个入口的实际 WPF 回归先在旧实现复现缺少字段标记，再验证修正、恢复、保存重开及扫描 CSV 一致。

`InitialIdentificationRangeTests.AllScansKeepTheKnownModeInsideBothDampingLimits` 用独立质量—弹簧解析模型验证 LSCF/VF、共享极点、矩阵 pLSCF 的候选阻尼筛选及正负频响方向，共 8 项。未更改求解公式。运行 `dotnet test ModalTesting.sln -c Release --artifacts-path artifacts/audit-0795 -p:UseSharedCompilation=false`；`OfflineValidation --initial-identification` 检查四种扫描的两种字段错误和宽窄布局，另运行 `--single-frf`、`--common-current`、`--user-manual`。仅使用隔离生成案例、硬件替身和离屏窗口。证据见 `docs/algorithms/evidence/candidate-range-feedback-0795.json`。



0.79.4 修复局部拟合诊断与检查恢复：`IsolatedModeFitter` 的共振覆盖使用实际频点边界，避免把自定义参数搜索范围误认为数据范围；`JointFitAssistant` 在裁剪／索引前调用既有 `SelectBand`，将无频点、频点不足或初值越界保留为该项失败原因。`JointTrialMetrics.Outcome` 与 `JointFitAssessment.Outcome` 统一界面、参数 CSV、检查 CSV 和报告状态；不修改主拟合参数，未完成指标保持空白。工程格式不变。

独立质量—弹簧解析模型回归覆盖正负系数和单条／联合／共同诊断；非均匀带间隙输入覆盖两端裁剪为空，桌面回归覆盖原结果、待提交编辑、保存重开与导出一致。运行 `dotnet test ModalTesting.sln -c Release --artifacts-path artifacts/audit-0794 -p:UseSharedCompilation=false`；`OfflineValidation --initial-identification` 增加实际扰动表的宽窄窗口、横向滚动、未完成状态及重开检查，另运行 `--single-frf`、`--common-current` 和 `--user-manual`。不同构建应使用独立输出目录，避免验证进程锁定程序集。验证均使用隔离解析工程和硬件替身，不操作实测文件、系统剪贴板或真实设备。详见 `docs/algorithms/evidence/local-fit-diagnostics-0794.json`。

0.79.3：`LocalModalBoundsModel` 向共用 `RealModalBoundRow` 提供初次拟合的上下文校验，补齐实际频段、初值位置、严格递增和相邻分界的字段反馈。编辑后刷新所有相邻行的 `ErrorsChanged`，避免只更新当前行；精修不传入此上下文，继续支持上下限相等的固定参数。Core 校验仅细化错误文字，不改变接受条件。`LocalBoundsContextWorkflowTests` 的 7 项用例先在旧实现复现失败；`--initial-identification` 增加 1/2/4 阶、宽窄窗口、越界/重叠及邻格修复检查。`--single-frf`／`--common-current` 复查结果切换、精修、保存重开和导出；`--user-manual` 更新范围重叠截图。

0.79.2：`IdentificationInputFeedback` 共用于单条和共同各识别入口，空消息折叠、长消息限高滚动、读屏提示和阻断颜色一致。单条局部错误移到固定操作区；`AnalysisInputFeedback` 区分手动初值无效与仍可自动推荐，忙碌状态不改变提示含义。共同范围恢复补发 `SharedLocalBoundsSummary` 通知。`IdentificationFeedbackWorkflowTests` 覆盖 13 项输入纠正、状态通知、方法切换、自动推荐与 CSV／重开保持；其中通知问题先复现失败再修复。`--identification-feedback` 验证七种方法变体的实际输入、禁用状态、宽窄窗口和滚动可见性；`--single-frf`／`--common-current` 同步复查既有结果流程。`--user-manual` 生成 62 页、58 张截图。

0.79.1：`LocalFitDraft` 为单模态、多模态联合及局部共同拟合比较已算输入与草稿，`FitDraftNotice` 共用提示和恢复入口。恢复只改输入，不重载结果、联动图或模态焦点，不代替测量条件确认。范围编辑器将等同默认的设置归一为空覆盖项，避免禁用自动推荐；模态数变化保留原范围并明确恢复步骤。`LocalFitDraftWorkflowTests` 覆盖两类 FRF 来源、默认语义、通知、恢复、保存重开和 CSV 一致。`--initial-identification` 增加三个局部入口的宽窄窗口与实际恢复按钮验证；`--user-manual` 生成 61 页、57 张截图。

0.79.0：`LocalModalSearchSettings` 统一局部三入口逐阶范围；`ModalDampingRange` 与稳定变化容差分离；`PoleAssignment` 进行全局一对一分配。`InitialIdentificationRangeTests` 覆盖高/低阻尼、三种局部拟合、四种扫描、近邻分配及矩阵 v2 兼容；`InitialIdentificationWorkflowTests` 覆盖校验、草稿恢复、保存重开、v42 拒绝新设置和 CSV 一致性。`OfflineValidation --initial-identification` 检查三种扫描入口和 1/2/4 阶范围编辑器、宽窄窗口、实际输入框与计算禁用。`--user-manual` 重新生成 60 页手册的实际截图与六个可搬移工程。全程使用生成数据，不操作实机或用户文件。

0.78.48 的 `SignalAnalysisView.RevealSignalPlot` 共用于峰值和削顶定位，等待目标页布局后滚动到实际图表，并在页面、布局或结果已切换时放弃过期滚动。`LocateSignalOverloadAsync` 同时重置纵轴以显示异常点。`SignalPlotNavigationWorkflowTests` 复现窄窗口旧滚动位置和纵轴缩放遮挡，检查宽窄页面、已有结果与 B 游标保留、保存重开及 CSV／原始文件一致。`OfflineValidation --signal-plot-navigation` 在实际主窗口点击按钮，直接断言目标位于视口内再截图，不由截图助手滚动目标；使用生成记录和隔离窗口，不访问实机、实测文件或系统剪贴板。

0.78.47 的 `LocateSelectedSignalPeak` 共用于峰值行选择和“查看峰值所在频谱”按钮；按当前有效选择重设频谱 A、横轴附近范围及自动纵轴。`CanLocateSignalPeak` 统一选中项、结果和忙碌条件，列表／谱型／通道变化及时刷新。`SignalPeakNavigationWorkflowTests` 覆盖三种谱型的真实按钮、手动移动视野与游标后的返回、无选择／搜索错误／忙碌／换通道状态、保存重开及 CSV／原始记录一致性。`OfflineValidation --signal-peak-navigation` 使用隔离主窗口、生成记录和实际按钮检查宽窄布局，不访问硬件、系统鼠标或剪贴板。单条／共同模态仍通过完整集成回归覆盖；算法和文件格式不变。

0.78.46 的 `SignalTransferView` 仅在拖选期间订阅当前图的 `AxisChanged` 与 `SizeChanged`；坐标系变化即取消旧手势，结束／取消时解除订阅并从原图移除临时框。四张频率图共用此实现，与时间框选的视图变化规则一致。`TransferBandGestureWorkflowTests` 增加四图的缩放、重置与尺寸变化回归；`OfflineValidation --transfer-gesture-viewport` 使用隔离主窗口覆盖宽窄布局、取消后重新框选、草稿保存重开及已归档来源只读。检查保留 H1 CSV 和原始记录哈希，不访问实际设备、实测文件或系统剪贴板。

0.78.45 的 `SignalTransferEditorModel.CanFocusBand` 与 `FocusBand` 共用 `TryFocusBand`，要求有限、递增且位于当前实际谱范围内；`SignalTransferView` 的定位按钮绑定此状态。查看允许 DC／谱缺口，归档仍由原 `BandError` 校验。频响图页使用最低图表高度与纵向滚动；滚动取消未完成的拖选，不将其他表格页置于无限高度布局。`TransferBandFocusWorkflowTests` 检查八类无效输入的按钮与四图范围、修正恢复、草稿恢复、只读／忙碌状态、紧凑布局、滚动取消及保存重开 CSV；`OfflineValidation --transfer-band-focus` 使用实际主窗口与按钮检查宽窄布局、错误及恢复、缺口、只读和重开。所有数据均隔离生成，不调用设备或系统剪贴板。

0.78.44 去掉 `ResetSignalZoomCommand`、`ResetZoomCommand` 和 `ResetSpectralZoomCommand` 的忙碌限制；只按已有记录／FRF／谱结果判断可用，与模态查看及 H1 编辑器的显示操作一致。计算、修改频段及采集输入的保护保持原样。`PlotResetAvailabilityWorkflowTests` 使用可取消导入阶段验证四类实际按钮、横纵轴恢复、输入／结果对象、CSV、保存重开及空工程状态；`OfflineValidation --plot-reset-availability` 在隔离主窗口以实际按钮调用检查宽窄布局和忙碌状态。完整集成回归覆盖既有单条／共同原重构、精修、切换、移除、保存重开及表格／导出；不访问真实硬件或用户文件。

0.78.44 同轮修正 `SpectraView` 的紧凑布局：外层滚动区与内容行最低 460 DIP 高度避免标题、工具栏和说明压扁谱图视口。内容高度跟随容器且至少 560 DIP，避免切到谱表时按全部数据行无限增高；检查同时限制表格高度与总滚动长度。`LegacyPlotsRemainReachableInCompactMainWindow` 检查 760×600 的空闲／忙碌主窗口中 H1、相干的滚动可达与至少 150 DIP 可见高度；界面检查同时覆盖 1200×820 和紧凑布局。测试清理先清空隔离工程，避免失败断言后的未保存对话框干扰结果。

0.78.43 的 `SignalAnalysisView` 将时间框选绑定到开始时的页面模型与图形；关闭选段、切换游标、隐藏波形、改变坐标范围／尺寸或离开上下文时取消。提交选段前先移除原图临时矩形，不接管 OxyPlot 自己的平移／缩放鼠标捕获。图表页加入滚动容器，活动图表行保留 240 DIP 最低高度，底部计算操作保持固定；滚动取消旧手势。`SignalTimeGestureWorkflowTests` 通过实际控件和事件共用坐标入口验证取消、正反向／Shift 拖选、单击不提交、四种布局、保存重开及 CSV／原始文件一致；`OfflineValidation --signal-time-gesture` 检查隔离主窗口的宽窄布局、切换和重开。与频响页既有取消规则一致，不修改分析器、模态模块或格式；单条／共同结果既有流程继续通过完整集成回归覆盖。

0.78.42 的 `SignalPreviewChannelName` 与预览通道数量使用相同上下文：有 `lastCapturePreview` 时取采集名称，否则取当前 `SignalCaptureSetup`，不让零样本／失败启动残留的名称覆盖新配置。`CapturePreviewContextWorkflowTests` 覆盖零样本中断、启动前失败、已有波形、增减与改名、实际窗口缩放、选择同步、保存重开及原始文件哈希。`OfflineValidation --capture-preview-context` 使用隔离容量与设备替身检查实际主页面、宽窄窗口和重开；容量故障恢复后再验证保存，不访问真实设备或记录。完整集成回归继续覆盖单条／共同结果切换、移除精修、保存重开和表格／导出。没有更改预览分组算法、采集或文件格式。

0.78.41 的 `SignalSetupWindow.CatalogChannelSelector` 直接绑定既有 `Channels`／`SelectedChannel`，与设置页及总览共用目标，不新增选择状态。档案说明放在操作区之后，确保窄窗口优先显示目标、分量与绑定／移动按钮。`SensorTargetWorkflowTests` 覆盖宽窄窗口的两个选择入口、绑定／移动状态、被替换档案保留、耦合保持与保存重开；`OfflineValidation --sensor-target` 使用隔离设备替身和实际控件，检查四个核心控件均位于滚动视口内。完整集成回归继续覆盖单条／共同结果切换、移除精修、保存重开及表格／导出。图解手册主体流程仍适用，新增入口补充在 `docs/user-guide/sensor-catalog.md`。

0.78.40 的 `SignalSetupEditorModel.Remember` 按传感器字段及灵敏度的有效性保留档案，不再被通道名称、测点、输入或调理错误阻止。`HasSensorErrors` 从既有错误字典筛选，传感器字段错误及分量冲突继续阻止覆盖原档案；完整配置仍使用原有校验。`SensorRetentionWorkflowTests` 覆盖新建／修改传感器的解除绑定、移除通道、更换、重绑及保存重开，另核对通道配置错误继续有效、无效传感器不覆盖旧档案。`OfflineValidation --sensor-retention` 使用隔离设备替身检查实际控件与宽窄布局，全程不启动采集。完整集成回归继续覆盖单条／共同结果切换、移除精修、保存重开及表格／导出。

0.78.39 的 `SignalChannelSetupDraft.Errors` 对原始电压跳过不参与快照的传感器名称、分量、型号和序列号；通道字段与硬件校验仍执行，草稿本身不被改写，切回传感器模式时重新检查。`SignalTypeSwitchWorkflowTests` 使用实际下拉框覆盖四类隐藏错误、保存重开、已有档案重绑、四类通道／硬件错误和其他活动轴的身份错误；`OfflineValidation --signal-type-switch` 使用隔离设备替身，在 1200×820／760×600 下检查切换、AC／IEPE 保留、原始电压及重绑保存重开，全程不启动采集。完整集成回归继续覆盖单条／共同原重构、精修切换、移除、保存重开和表格／导出，不修改计算模型或格式。

0.78.38 的 `SignalSetupWindow` 补齐测点、型号、序列号的错误定位映射，使用 Loaded 阶段等待页签内容可见后聚焦；排队操作检查窗口、通道、页签及当前问题，关闭时取消。滚动范围包含标签、输入和行内错误。文本字段共用 `ChannelFieldErrors`，错误字典提供字段名及具体原因，移除传感器末尾重复的整通道汇总。`SignalSetupErrorFocusWorkflowTests` 覆盖七类字段的宽窄布局、其他通道／档案页入口、修正和保存重开，以及四种后续操作保护；`OfflineValidation --device-setup-consistency` 调用 `ValidateChannelErrorFocus`，不替软件补做滚动或聚焦，直接检查应用后的焦点和可见区域。完整集成回归继续覆盖单条／共同原重构、可用精修、切换、移除、保存重开、表格及导出；不操作真实设备或用户窗口。

0.78.37 的 `SignalSetupWindow` 在应用校验失败后利用编辑器完成校验时发布的 `ValidationSummary`，更新第一个未解决问题；全部有效时清除该提示，关闭窗口时解除订阅。其他操作异常不按字段校验自动清除。只读总览及档案目标通道的字段绑定不参与输入错误装饰，行状态及可编辑控件校验继续保留。`SignalSetupFeedbackWorkflowTests` 操作真实输入框检查名称、重复输入、灵敏度、跨通道剩余问题、取消及保存重开；`TransferResponseSelectionWorkflowTests` 补充 H1 响应选择器重算、恢复与减少通道的检查。`OfflineValidation --device-setup-consistency` 额外检查耦合失败后的实际应用提示及 1200×820／760×600 布局；旧 `--signal-setup` 检查不再手动清空提示来掩盖残留。完整集成回归继续覆盖单条／共同原重构、可用精修、切换、移除、保存重开、表格和导出，图解步骤不变。

0.78.36 将 `SignalTransferView` 的频段框选绑定到开始时的编辑器与 PlotModel；上下文变化、进入忙碌、关闭框选、切换页签及卸载时取消，始终从原图移除临时矩形。鼠标释放时先结束手势，再提交频段，防止绑定同步重建后误用新图。四张图共用同一逻辑，正常正反向框选及单击行为不变。`TransferBandGestureWorkflowTests` 不使用系统鼠标，调用实际事件处理所用的坐标入口检查旧手势取消、重新框选和草稿恢复；`OfflineValidation --review-feedback` 额外通过实际曲线选择框检查宽窄布局与保存重开。其余单条／共同模态交互由完整集成回归覆盖；算法、文件格式与图解步骤不变，继续适用 0.78.34 手册。

0.78.35 移除单条 `ResetAnalysisZoomCommand` 和共同 `ResetCommonZoomCommand` 的忙碌限制；它们只恢复图表显示，不修改识别输入或计算结果，与 `ModalComparisonModel.ResetCommand` 及局部共同拟合一致。`ModalBusyPresentationWorkflowTests` 用取消导入时的挂起状态，覆盖八种原重构／精修组合的实际按钮、未完成设置、频率与纵轴恢复、联动窗口独立范围及 CSV／保存重开；空工程仍禁用重置。`ValidateModalPageZoom` 在 `--single-frf`／`--common-current` 两个既有离屏入口中，额外验证五种方法主页面忙碌时的 1200×820／760×600 布局和实际按钮点击。图解步骤不变，继续适用 0.78.34 手册。

同轮将集成测试的两套 STA 包装统一为 `StaDispatcher`，只在 dispatcher 结束且所属线程退出后完成测试。`DispatcherLifetimeTests` 以可控制的关闭阶段验证此顺序；构造窗口的测量项测试先清空隔离工程再关闭，避免排队的未保存确认干扰线程清理。这只改变测试设施，不改变应用退出逻辑。首次 CLR 断言及中间测试超时保留在本轮证据中，不将测试流程修正等同于已证明该 CLR 断言的根因。

0.78.34 将单条批量范围应用失败保存在对应精修草稿，通过既有 `ComplexSearchError`／`RealModalSearchError` 显示并阻止读取；实际编辑、成功应用或恢复设置后清除，普通刷新和同值初值绑定不会清除。`RefinementDrafts` 在计算另一种精修时保留该状态。共同模块的 `CommonSearchEditor.Read` 同样拒绝未解决的应用失败，避免直接调用绕过按钮校验。`ModalDefaultsFeedbackWorkflowTests` 覆盖五类实际控件、越出分析频段的继续精修初值、独立文件错误、恢复设置及参数导出／保存重开。`OfflineValidation --modal-defaults-feedback` 使用隔离主窗口检查 1200×820 与 760×600 下局部提示的可达性、修正后的消失和绑定错误。

0.78.33 移除单条 `AnalysisCurve` 与 `ShowSingleRefinementComparison` 的忙碌拒绝条件，与共同模块的查看行为一致；结果切换及计算命令仍保留各自保护。`ModalBusyPresentationWorkflowTests` 在可取消导入的忙碌阶段操作主页面和联动窗口的真实控件，覆盖三条识别路径、七种原重构／精修组合，检查曲线、叠加、查看频段、结果对象、保存重开及参数 CSV 一致。完整回归同时覆盖移除精修、表格与导出；所有工程和窗口离屏隔离。针对性命令：`dotnet test tests/ModalTesting.Integration.Tests/ModalTesting.Integration.Tests.csproj --artifacts-path artifacts/modal-busy-tests --filter FullyQualifiedName~ModalViewingControlsStayInSyncDuringCancelledWork`。

0.78.32 在 `ApplyCaptureProgress` 首次进入自动结束时同步刷新实时敲击提示与撤销命令。`CaptureAutomaticStopWorkflowTests` 以容量不足／容量查询失败触发真实记录器结束，并暂停替身释放，检查 WPF 绑定即时更新。`OfflineValidation --capture-automatic-stop` 另覆盖宽窄窗口、未达标无自动 H1、已有复核保存重开；所有数据和设备均隔离。采集卡片增加滚动容器并保留预览行最小高度，避免错误条或记录列表出现后压扁图形；同一回归文件覆盖紧凑及宽窗口的预览高度和可达性。

0.78.31 的实时敲击启动及停止提示按当前生命周期刷新；`ReadLiveImpactSettings` 统一行内错误与开始前的触发量程校验，`SignalStartBlockReason` 给禁用按钮提供当前设备／通道／采样率／敲击原因。`ActiveImpactRate` 使用活动数据源的实际采样率，避免写盘进度尚未到达时倒计时缺失；预计设置与实际采集中标签分明，保持请求值及分段点数不变。倒计时仍包含完整连击保护间隔，不修改识别或接受规则。`ClearCurrentProjectSignal` 同步清空实时样本数、速率和存储状态。`CaptureLifecycleFeedbackWorkflowTests` 与 `OfflineValidation --capture-lifecycle` 使用可暂停替身覆盖启动、停止、超量程、实际采样率、自动 H1、工程重开及宽窄布局，不访问硬件。

0.78.30 的 `ReadSignalCaptureInputs` 为采集、独立线路检查与设置区错误共用预检，不创建任务；设备、采样率或通道变化同步刷新可用性与错误。侧栏通过同一耦合解析显示有效值；编辑器保存非 DC 的默认耦合，旧格式 DC/off 仍可省略。`CouplingChoices` 保留不兼容的原值供显式纠正，校验仍依照 `Couplings`。`DeviceSetupConsistencyWorkflowTests` 覆盖四类设备失配、修正恢复、自动映射重复、实际 WPF 选择器、记录及工程重开。`OfflineValidation --device-setup-consistency` 检查宽窄窗口的主页面及通道窗口；既有 `--capture-input-consistency` 继续检查采样率与独立检测。

0.78.29 的 `NiDeviceCapabilities` 查询设备属性并验证同步连续电压能力，不按型号决定采集可用性；型号差异只用于已验证的线路检测与 IEPE 稳定时序。`NiDaqmxNativeApi.Capabilities` 按本机 NI-DAQmx ANSI C 头文件声明读取数组及标量；枚举不创建任务，能力失败以单设备原因返回。NI 9234 在 Start 后舍弃按实际采样率计算的稳定期样本；无检测适配使用明确的 `NotSupported` 快照，不混同读取失败 `Unavailable`。接口仍限单设备同步、对称量程与既有采样范围。`NiDeviceCapabilitiesTests` 覆盖查询、配置校验、稳定样本、取消和关闭；`DeviceCapabilityWorkflowTests` 覆盖 WPF 选项、刷新保留、保存重开与实际采样率。`OfflineValidation --ni-capabilities` 检查隔离主窗口、通道窗口及宽窄布局。实机验收尚未进行。

0.78.28 补充 `LiveImpactRejectedReplacementWorkflowTests`：模拟前三击中第二击分别因过载、尾部、预触发或连击被排除，暂停输入确认仍在采集、合格 2/3，再补第四击并验证自动 H1、原始文件长度和保存重开。另覆盖前三击全失败以及未达标手动停止/数据源结束。既有 `LiveImpactSignalSource` 按接受数达标的条件保持不变；未在当前源码复现按总次数结束的问题，不将本次展示修正声称为已定位该实机故障。`--live-impact-replacement` 生成接口验证宽窄窗口，展示排除数、补敲数和停止原因；不访问实机或用户记录。

0.78.27 的 `MainWindowViewModel.CaptureInputs` 统一采集与独立 IEPE 检查的数值解析、设备条件和输入配置。采样率不接受数字分组符，按设备上下限及通道总采样率限制检查；输入、设备和通道变动同时更新错误、操作可用性及敲击时长。IEPE 不依赖敲击角色、次数或阈值。`LiveImpactCaptureDraft.Parse` 同样拒绝数值分组符并提供中文字段错误；未填好参数时不显示残缺计数或邀请开始。`CaptureInputConsistencyWorkflowTests` 覆盖错误输入、区域设置、请求/实际采样率、实际 WPF 按钮刷新和忙时编辑保护；`OfflineValidation --capture-input-consistency` 用生成接口在宽窄窗口检查输入和独立检测。无需连接真实设备，工程格式保持 v42。

0.78.26 修正 `CreateSavedTransferEditor` 的敲击预览默认响应，按已归档 `ResponseChannel` 定位复核响应索引；不修改原始快照或 H1。`SignalTransferEditorModel` 统一维护波形上下文、空状态与读取可用性，页面显示候选／时间／决定／通道，并用图例标识曲线；切换响应仍按需读取，避免显示旧通道。草稿恢复保留 `ImpactTab`，不再将波形页改为候选页。`ImpactWaveformContextWorkflowTests` 覆盖不同归档响应、保存重开、未识别／换响应／原记录未打开／不完整片段的实际 WPF 状态；`OfflineValidation --impact-waveform-context` 使用生成记录和隔离主窗口验证按钮、选择器、图例及 1200×820／760×600 布局。谱算法、导出语义和工程格式不变。

0.78.25 的 H1 频段和敲击设置复用 `ModalScanInput` 的有限数值／整数规则，拒绝逗号与分组符并显示具体字段；物理范围仍由 Core 校验。`SelectSignalRange` 按 `SignalSampleRange` 比较实际样本区间，同区间的完整记录、可见范围和拖选操作不失效结果；实际改变或纠正无效时间仍走原清理流程。`CanRestoreSignalCalibration` 统一恢复按钮与直接调用的可用条件，保留其他通道。敲击设置页的 `ImpactInputErrorText` 和识别按钮置于说明之前，长说明默认折叠。`SignalInputConsistencyWorkflowTests` 覆盖实际输入框、区域设置、按钮恢复、同区间的结果／游标／缩放／CSV、保存重开与原始文件哈希；`OfflineValidation --signal-input-consistency` 检查生成数据的实际主窗口及 1200×820／760×600 布局，并检查窄窗口中的错误和按钮边界。算法与工程格式不变。

0.78.13 的 `CommonComparisonModel` 同时适配局部、共享极点及矩阵当前结果，局部绘图数据由 `LocalSharedPresentation` 映射，保留原有物理语义。两类结果面板通过 `ModalComparisonWindow.ShowCommon` 在所属主窗口中复用同一图窗，关闭后由既有 `Dispose` 解除订阅。工程恢复期间暂缓共同图窗刷新，待结果和工作位置恢复完成后统一通知，避免中间默认方法清空同输入缩放。`CommonViewerMethodWorkflowTests` 验证三方法、原 FRF／旧 H1、当前导出、同工程缩放及窗口复用；`ValidateCommonViewerMethods` 通过实际按钮和选择器检查 1200/760 宽度、隐藏返回、重开与空结果。旧 `LocalSharedComparisonModel` 已移除；下方 0.78.10 为历史实现说明。

0.78.12 的 `MainWindowViewModel.SingleMethodNavigation` 按 `(source, method)` 缓存单条分析会话草稿。首次进入已有结果的方法取实际频段，首次进入未计算方法继承当前输入；方法切换通知输入区与结果区，跨频响项继续复用 `MeasurementDrafts`。工程 v42 的 `workbench.singleAnalysis` 只持久化各频响项的来源／方法，校验 ID、枚举与唯一性，不持久化未提交数值文本；缺省保持旧工程默认行为，缺失的旧 H1 来源回退到可见的当前频响项。共同方法不再仅在多方法有结果时保存导航；恢复尚未计算的方法保留既有 CMIF 输入，不调用清空结果的恢复入口。方法／来源改变标记工作位置待保存，同值赋值不标脏。`SingleMethodNavigationWorkflowTests` 覆盖三种结果并存、来源、草稿、切换项、新实例重开、CSV、删除与旧格式；存储测试覆盖版本门槛和无效导航。WPF 两个入口继续验证原／精修和方法选择，新增单条实际选择器、输入框、联动图窗与宽窄截图检查。

0.78.11 将单条局部拟合适配到既有 `SingleComparisonModel`，页内曲线使用 `ModalResultPlots` 和 `LinkedFrequencyPlots`，参数表使用 `ResultTableCopy`、`ResultTableSort`、`ResultTableFocus`。`LocalAnalysisSnapshot` 保留带符号静柔度模型；输入采样指纹、测量 ID 和方法隔离查看状态，模态选择只更新标记。工程恢复期间暂缓展示中间状态，待旧 H1 与拟合结果全部恢复后统一刷新，避免图窗丢失选择和缩放；编辑测点信息也刷新图窗。`LocalSinglePresentationWorkflowTests` 覆盖单模态／联合、原 FRF／旧 H1、方法切换、复制、缩放、保存重开与 CSV 原文一致；`--single-frf` 加入实际主窗口和联动图窗的 1200/760 宽度检查。手册新增局部拟合两页可选练习。

0.78.10 的 `LocalSharedComparisonModel` 只把局部共同拟合的已算结果适配到 `ModalComparisonModel`，保留相对实振型、不提供虚构精修或质量参数。`LocalSharedResultPanel` 使用现有 `ResultTableCopy`、`ResultTableSort`、`ResultTableFocus`；页内曲线也改用 `ModalResultPlots` 和 `LinkedFrequencyPlots`，切换模态仅更新标记，不重建频响。参数与振型导出经 `PrepareSharedExport` 选择明确内容。`CommonSelectionPending` 只读取当前高级方法，避免另一方法的候选草稿提示串入局部页。`LocalSharedPresentationWorkflowTests` 覆盖原 FRF／旧 H1 输入、带符号分量、曲线与缩放、复制、清除、保存重开和 CSV 一致；`--common-current` 追加实际主窗口与多频响窗口的宽窄检查。单条和共同既有入口继续回归，未操作真实采集、用户窗口或系统剪贴板。

0.78.9 的 `RealModalBoundRow` 通过 `INotifyDataErrorInfo` 暴露逐字段错误，直接复用 `RealModalBounds.Validate` 的有效范围规则；每次编辑通知上下限双方，不改变原文、默认值、求解器和保存结果。`ModalBoundsEditor` 标出无效字段并将阶数、字段及原因提供给工具提示和辅助技术，冻结模态序号列，禁用范围表列重排。`ModalBoundValidationWorkflowTests` 覆盖五类精修的真实控件、错误恢复、固定参数及非有限／过大／极窄范围；两套界面回归调用 `ValidateBoundFields`，检查实际主窗口、宽窄布局、序号冻结、CSV 不变及重开。手册新增一个故意填错后恢复的练习。

0.78.8 的 `RefinementChangesTable` 共用于单条与共享极点复数精修前后参数，复用 `ResultTableCopy`／`ResultTableSort`，列名及显式完整精度复制绑定保持一致。共同前后误差表采用相同组件行为。`RefinementTableCopyWorkflowTests` 先复现两入口整行选择，再核对实际表头排序、选区、中文表头、完整数值及移除清空；两套 WPF 入口追加 `ValidateRefinementTables`，实际复制按钮可用性、排序、宽窄截图、CSV 原文不变和保存重开均检查，不写入系统剪贴板。旧表的原始复制值本已保留精度，本轮不声称修复数值舍入缺陷。手册增加实际精修前后表的截图与操作。

0.78.7 移除矩阵精修面板独立的 `MatrixDynamicsPlot` 和当前行状态，参数／曲线统一使用 `CommonCurrentPanel`。五类“查看精修结果”命令复用现有结果选择；单条复用 `RequestSingleModalResults`，共同通过输入指纹、方法和结果类型校验一次性定位请求。`ModalRefinementResultWorkflowTests` 覆盖五种精修的草稿保留、导出原文一致、保存重开、移除失效及旧请求丢弃；两套 WPF 入口调用 `ValidateRefinementResultNavigation`，实际点击按钮并检查顺序、当前结果、参数页定位和宽窄布局。矩阵专项验证也使用统一结果区。

0.78.6 的矩阵精修导出复用 `SelectCommonResult`／`PrepareCommonExport`，UI 来源列表不再重复提供 `MatrixDynamics`，底层旧格式和模型包仍可通过 `ResultExport` 调用。`ClearMatrixDynamicsCommand` 为本类移除，顶部当前移除委托到同一实现。`ModalExportConsistencyTests`、`MatrixDynamicsWorkflowTests` 检查双入口 CSV、边界草稿、保存重开和旧模型包兼容；`ModalErrorTableWorkflowTests` 核对误差表单元格复制、完整精度及曲线焦点。`--common-current` 内的 `ValidateModalExportConsistency` 使用实际按钮与选择器复查窄／宽窗口、复制选区保持、当前结果和本类移除的区别；不写系统剪贴板。共享表格仍使用 `ResultTableCopy`、`ResultTableFocus` 和 `ResultTableSort`。

0.78.5 补充共同结果移除与导航回归：`CommonCurrentRemovalTests` 验证原重构不能删除隐藏精修，识别页及结果页导出同一当前结果；`SharedRealWorkflowTests` 核对两类精修互不影响。`--common-current` 用实际选择器检查按钮状态及两种方法、识别／结果两步骤的滚动复位；`--modal-selection-ui` 检查三个入口的候选列表都紧随稳定图。单条面板的“移除本类精修”仍按明确的面板类型执行，不能套用共同页“当前结果”的判断。

同步维护规则更新：2026-11-28；环境清单记录日期：2026-11-05。

## 单条与共同模态同步维护

0.78.3 的稳定图选择共用 `ModalCandidateSelection`、`PolePlotInteraction` 和 `CandidateInclusionTemplate`：点图切换选入、表格行仅查看；只沿扫描的前序链接替换普通链代表。矩阵重复组不进入普通链替换。统一的 `--modal-selection-ui` 检查三个实际入口在 1200×820／760×600 下的图点、复选框、拖动、滚动位置与绑定；同时运行下面的单条／共同当前结果检查和 `--polyreference-ui`。`ModalSelectionInteractionTests` 核对原结果、导出及保存重开，`ModalSelectionValidationWorkflowTests` 保留空选和重复组冲突检查。

0.78.4 的图例布局由 `ModalCandidateSelection.ConfigureLegend` 统一创建，选入覆盖层始终位于查看链之前，避免点击后图例条目交换位置。`--modal-selection-ui` 同时检查图例的实际边界、窄窗口换行、绘图高度、图例点击不选点，并保存实际控件的独立图表截图；不同算法保留各自的稳定状态含义。

用户要求两边共用的操作同步优化；新增查看、复制、保存、导出或精修交互时，要一起检查单条和共同模块。仅输入组织、求解约束、模态分量／归一化与物理解释可以按模型类型不同。

`ModalComparisonModel` 管理共用的曲线形式、选择显示、缩放与事件释放，`SingleComparisonModel`／`CommonComparisonModel` 只映射已计算结果；`ModalComparisonWindow` 是唯一联动窗口。`ModalResultPlots`、`LinkedFrequencyPlots` 和 `ResultTableCopy` 共用。模态下拉项保留未变化对象的身份，避免 WPF 重复更新集合后选择框空白。参数表和导出仍由各自领域模型提供，不在显示层重新拟合或归一化。

共用行为修改必须同时运行 `CommonPresentationWorkflowTests`（`CommonCurrentWorkflowTests` 的 partial 文件）与 `SinglePresentationWorkflowTests`（`RealModalWorkflowTests` 的 partial 文件），并在有界面变动时运行下面两项实际 WPF 检查。检查使用隔离文件、捕获绑定错误与不同窗口尺寸，复制文本与 CSV 逐值核对，不修改用户剪贴板、不访问硬件。

```powershell
dotnet run --project tools/validation/OfflineValidation --artifacts-path artifacts/isolated-build -- --single-frf
dotnet run --project tools/validation/OfflineValidation --artifacts-path artifacts/isolated-build -- --common-current
```

两边均覆盖原重构及可用精修、选择标记、切换结果保留频段、结果移除、事件释放和导出来源。数据格式／求解器／精修边界变动还需运行相应 Core、Numerics、Storage 和完整集成测试。

频响项切换还需运行 `ModalNavigationWorkflowTests.cs` 中的单条／共同回归。单条识别草稿属于测量项，以测量 ID 和扫描对象核对归属；共同搜索草稿属于共同输入，不随当前频响项切换。两边的未计算编辑只在会话内保留，保存／导出读取已计算模型，重新打开工程恢复应用值。上述两项 WPF 检查也使用真实选择器和输入框检查切换后显示与操作状态。

候选评估和边界续扫使用 `MainWindowViewModel.CandidateRefresh.cs` 的刷新入口；新扫描／重构或恢复工程仍按各自流程加载设置。涉及评估刷新时运行 `CandidateRefreshWorkflowTests.cs` 与 `SingleScanDiagnosticsWorkflowTests.cs`：检查两类精修草稿、共同输入草稿、候选焦点、取消保留，以及已计算参数和导出内容。上述 WPF 检查包含重新评估后继续编辑输入框，防止只验证 ViewModel 而漏掉界面状态。

单条和共享极点候选列表统一使用 `CandidateRowFilter`：筛选和链折叠均保留勾选项与当前焦点，各自推荐依据仍由对应模型提供。修改此规则时运行 `CandidateVisibilityWorkflowTests.cs` 的成对检查；共同判据草稿比较应用值，通知状态摘要，但不自动重算或改写保存结果。WPF 检查使用实际筛选框、展开复选框及判据输入控件核对显示。

扫描草稿回归见 `ModalScanDraftWorkflowTests.cs`，覆盖单条、共享极点与矩阵入口。共同输入差异集中在 `MainWindowViewModel.CommonScanDraft.cs`，同时通知识别页、结果页及计算命令；命令和直接调用都须阻止按旧扫描计算。候选重新评估继续作用于保存扫描并保留草稿，不与扫描应用混淆。恢复数值必须保留完整精度，避免刚计算／重开即误报待扫描；整数阶次使用与解析相同的整数规则。两项 WPF 检查包含真实阶次输入、按钮禁用／恢复和结果页提示。

恢复扫描设置使用 `MainWindowViewModel.ScanRecovery.cs`，只写当前扫描输入，不调用完整结果恢复入口；不得清空候选选择、推荐判据或精修草稿，不改当前模型或工程脏状态。`ScanRecoveryWorkflowTests.cs` 覆盖单条三种结果、共同两条路径的原重构／精修、候选与边界保留、CSV 原文一致、保存重开及输入源恢复。共同状态集中在 `SharedModalView` 的步骤栏下方；步骤切换在布局更新后滚到顶部，忽略内部选项卡冒泡事件。`ModalScanDraftUiValidation` 使用实际按钮自动化调用检查恢复、提示隐藏、原输入值回填和跨步骤滚动；不接触系统剪贴板或用户窗口。

精修草稿比较统一使用 `ModalSearchComparison` 的数值与边界规则；单条恢复位于 `MainWindowViewModel.RefinementRecovery.cs`，共同由 `CommonSearchEditor` 记录已应用设置并提供恢复命令。只恢复本类搜索输入与求解选项，不重载结果或清除其他草稿；缺失的复数初值不可假装恢复。`RefinementRecoveryWorkflowTests.cs` 覆盖四条路径、全部结果选择、逐字段修改、取消／成功计算、旧设置、移除初值、CSV 原文一致及保存重开。`RefinementRecoveryUiValidation` 在两项 WPF 检查中操作实际恢复按钮，检查提示、输入回填及结果／导出保持。

结果查看定位使用 `ModalModeFocus`，以输入范围和极点标识关联，不以表格行号关联。单条 `SelectedEquivalentPoleKey` 映射到当前参数行；共同分量按同一规则更新。增删其他极点保留焦点，焦点被移除则采用当前第一项，输入变化时重置。联动模型只在同一输入内复用 `ModalPlotMode`；窗口在 ItemsSource 更新后修正可能出现的 `SelectedItem` 非空但 `SelectedIndex=-1` 状态，保留绑定。`ModalFocusWorkflowTests` 与 `ModalFocusUiValidation` 覆盖重编号、移除焦点、重新加入及同名极点出现在不同输入的情况，WPF 检查实际下拉框文字、参数表当前单元格及图上标记。

导出频段检查共用 `CurveExportValidation`，界面只扫描已有频点，不在每次输入时生成工程快照或导出表；真正写入前仍由 `ResultExport` 验证。单条与共同导出结果选择器均按结果类型绑定，忽略集合刷新时的临时空值，避免 SelectedItem 非空但 SelectedIndex 为 -1 的空白显示。报告使用完整已提交输入，不能因 CSV／FRF 频段草稿失效而禁用；报告区放在导出设置之后，紧凑窗口优先呈现输入与行内错误。`RefreshExportState` 的普通刷新保留适用的内容，主动切换来源或参数导出入口仍应用相应默认值。`ExportInteractionWorkflowTests` 覆盖无效频段、旧／新 H1 缺口、直接写入保护、切换来源和三类模态重新计算；`ExportInteractionUiValidation` 同时检查真实选择器、输入框、行内错误、命令状态、保存重开及小窗口布局。

0.77.10 的共同方法导航使用 `MainWindowViewModel.CommonMethodNavigation.cs`：共用输入编辑区按方法保存会话草稿，并以已计算输入指纹限定作用范围；首次选择已有结果的方法回填其应用输入，未计算方法继承当前可用输入。切换时只更新共用编辑字段，不调用完整结果恢复入口，以保留候选和精修草稿；频响勾选恢复完成后再回填该方法的测量条件确认状态。新建／打开工程清除草稿，同一方法重复赋值不生成脏状态。`CommonMethodNavigationWorkflowTests` 覆盖三种方法、H1／FRF 来源、保存重开和空查看器；`CommonMethodNavigationUiValidation` 操作实际方法选择器、频段和频响勾选。两条 WPF 回归中的 `ModalFocusUiValidation` 同时检查新工程清空结果选择器、模态和曲线。

0.77.11 区分共享极点结果清除和工程初始化：清除／失效保留当前输入选择、扫描判据及一致性数值门槛；新建／打开无结果工程重置默认阶次。`InvalidateCommonInputConfirmation` 在移除结果前保留该方法的会话输入（尚未查看的方法采用原应用输入），更新其作用范围并撤销本方法条件确认，避免污染其他方法。`CommonResultResetWorkflowTests` 覆盖主动清除、当前／非当前方法失效、局部 H1、原重构／精修的 CSV 原文一致、保存重开和新工程默认值；两条 WPF 入口调用 `ModalResultResetUiValidation`，操作实际输入与清除按钮，检查可见设置及命令状态。

0.77.12 的数值文本解析共用 `ModalScanInput`，只负责字段名称、整数、有限数值和固定小数点；算法范围约束仍由 Core 检查。`MainWindowViewModel.SingleScanInput.cs` 使用 `AdvancedModalResult.SelectBand` 预检，缓存相同不可变 FRF 与扫描选项的检查结果，避免候选／曲线通知反复扫描输入；新输入重新检查，无输入时释放缓存。扫描入口仍独立验证；`CanRunAnalysis` 与按钮旁错误使用同一状态。`ModalScanValidationWorkflowTests` 覆盖无效设置、LSCF／VF、数据切换、三类结果及保存导出；两套 WPF 入口的 `ModalScanInputUiValidation` 使用真实输入框验证禁用／恢复和紧凑窗口错误可见性。

0.77.13 的 `MainWindowViewModel.CommonInput.cs` 统一局部共同拟合和矩阵输入的构建及中文解析。局部拟合只在当前方法为局部时预检，真正计算仍重新构造快照；CMIF 复用矩阵预检，不依赖 pLSCF 的次数与稳定判据。共享极点／矩阵的检查同时给出尚未确认测量条件的原因，`CommonInputError` 按方法映射到输入页，返回输入的命令不改变声明。`CommonInputReadinessWorkflowTests` 覆盖命令通知、FRF／H1、取消／保存结果保护、三类共同结果导出及方法切换；`CommonReadinessUiValidation` 在共同 WPF 检查中操作真实确认框、返回按钮和 CMIF 频段输入。单条 WPF 检查仍同步运行。

0.77.14 将单条／共享重构的候选校验提取到 Core 的 `AdvancedModalResult.ValidateSelection`，由数值重构和界面共同调用；保留原有 1—16 个、去重、稳定链和相对极点间距规则。矩阵仍使用独立的 `PolyreferenceReconstruction.ValidateSelection`（1—32 个、重复组／稳定链规则），只补充错误定位信息。`MainWindowViewModel.ReconstructionInput.cs` 仅检查已存极点，不做矩阵分解，命令、提示和直接调用保持一致；尚无候选推荐时保留原状态说明。`ModalSelectionValidationWorkflowTests` 覆盖近乎重复、超限、链冲突、正常近频／重复组、空选择、原重构／精修保存导出一致性；两套 WPF 检查使用真实候选复选框，核对禁用、纠正、提示和紧凑布局。

0.77.15 的 `ModalSearchInput` 共用于四条精修路径，频率文本使用 round-trip 格式，普通百分数先按十进制缩放；极小／极大数仍使用浮点转换。`ModalSearchComparison` 对频率边界逐值比较，阻尼只容许两个 ULP 的单位换算差异，固定／可搜索状态必须一致，避免窄范围修改被原相对容差掩盖。数值字段标签复用 `ModalScanInput`，单条直接提交先解析范围再进入忙状态。`RefinementInputPrecisionWorkflowTests` 覆盖真实拟合、保存重开、恢复、CSV 一致、范围微调、固定切换、极小百分数与错误定位；两套 WPF 回归的 `RefinementInputUiValidation` 编辑实际逐阶输入框，检查四个字段、按钮和紧凑窗口提示。求解器、边界分类及数据格式不变。

0.77.16 将零幅值相位的空值规则收敛到 `ModalResultPlots.Component`，共同结果、单条／共同联动窗口、旧共同图及已存单条分析图保持一致。只对精确零幅值返回 NaN，非零弱值保留相位。共同结果页通过 `ResetCommonZoomCommand` 调用既有 `LinkedFrequencyPlots.Reset`，恢复水平范围及各图纵轴，不重建模型。`ModalPlotWorkflowTests` 覆盖七种原重构／精修组合的五类曲线、叠加、CSV、保存重开、重置和旧分析图；两套 WPF 入口调用 `ModalPlotUiValidation`，检查真实曲线选择器、重置按钮、空缺渲染和紧凑窗口。工程格式与算法不变。

0.77.17 的频点读取共用 `ModalResultPlots.ConfigureTracker`：设置 `CanTrackerInterpolatePoints=false` 并统一曲线名称、频率、物理量及单位。主结果、联动窗口、原重构叠加、实模态图、共同旧视图及已存分析均复用，已存图快照保留设置。`ModalTrackerWorkflowTests` 通过实际图表坐标变换和命中测试复现 179°／−179° 插值成 0° 的问题，并覆盖七种结果组合、曲线形式、保存重开、导出不变及旧查看入口；WPF 的 `ModalTrackerUiValidation` 在单条／共同检查中显示真实游标，检查中文读数、单位和紧凑布局。求解器、数据及文件格式不变。

0.77.18 的 `ResultTableFocus` 共用于单条／共同参数表，重回页面时将当前单元格同步到模型当前查看的模态。根据表中实际行解析对象，保留可见列及复制选区，隐藏列改用首个可见列，无结果时清空当前单元格。`ModalTableReturnWorkflowTests` 使用真实离屏 WPF 页面卸载／加载，覆盖七种结果组合、反复返回、移除精修、隐藏质量列、保存重开、新工程及 CSV 不变；两套界面回归的 `ModalTableReturnUiValidation` 使用实际主窗口页面与联动窗口选择器检查参数行、曲线标记和不同窗口尺寸。不操作用户窗口或剪贴板。

0.77.19 的 `ResultTableSort` 共用于单条参数表及共同参数／分量／误差表。排序状态以列对象和方向保存，支持 Shift 多列优先级；ItemsSource 绑定启用 `NotifyOnTargetUpdated`，在 WPF 替换集合视图后恢复排序和表头箭头；共用 `SortableResultHeader` 显式显示方向，避免现有表头背景下方向不可见。页面脱离时的空 DataContext 不清除会话顺序，真实空结果清除；隐藏或移除的列不再参与排序。`ModalTableSortWorkflowTests` 覆盖七种结果组合、完整精度复制与 CSV 原文一致、模态定位、移除、保存重开、新建、多列及隐藏质量列。两套 WPF 入口调用 `ModalTableSortUiValidation` 操作实际列标题、结果及曲线选择器，检查不同窗口尺寸与页面返回。排序不写入工程，不调整模型编号或导出顺序。

0.77.20 的 `ModalComparisonWindow` 使用共用 Grid 排版图卡：标题自动高度、幅相按剩余高度分配，单曲线隐藏第二行。保留绘图区最小高度（幅相各 125、单图 250 个 WPF 逻辑单位），与 UniformGrid／ScrollViewer 配合；布局测量决定何时滚动。`ModalPlotCard` 不再按窗口总高减常数或设置固定图高。`ModalViewerLayoutWorkflowTests` 覆盖七种结果组合和三条路径的 80 字标签、五种曲线、720×540／720×800／1280×1100 布局、缩放保留、移除、保存重开与 CSV 原文一致。两套 WPF 入口调用 `ModalViewerLayoutUiValidation` 操作实际选择器，核对长标题和滚动到底部可到达最后一张图；只使用生成工程与离屏窗口。

0.77.21 的联动图窗把 Save／SaveAs 路由到所属 MainWindow，沿用保存、另存与旧工程升级流程；显示工程状态及本图窗发起的保存错误。PrepareExport 由单条／共同适配器调用既有领域入口。导出时隐藏图窗，再打开使用 ShowForReview 恢复原窗口、曲线形式、模态与缩放；关闭时解除模型及保存状态订阅。ModalViewerActionWorkflowTests 覆盖七种结果组合的真实保存、文件占用失败与重试、导出 CSV 一致性、忙碌禁用、原结果回退、重开工程、无结果禁用、最小化恢复及关闭释放。另存命令使用假 owner 验证转发，不弹出文件对话框。ModalViewerActionUiValidation 使用三条路径的实际离屏按钮检查保存／导出／关闭及小窗口错误布局；不访问用户文件、设备或剪贴板。

0.77.22 的查看频段与模态定位集中在 ModalComparisonModel.ViewRange.cs，共用于单条和共同图窗。LinkedFrequencyPlots 通知频率轴变化，输入框以可往返解析的数值回填；直接编辑不会改变曲线，应用或 Enter 才设置范围。定位保留已有频宽并限制在计算频段内，纵轴独立。重置清除未应用草稿；同一输入重建图卡保留草稿，新输入清除；释放联动器时解除范围订阅。ModalViewRangeWorkflowTests 覆盖七种结果组合、窄频段精度、无效输入保护、鼠标范围回填、结果切换／移除、保存重开、CSV 原文及工程未修改状态。两套 WPF 检查调用 ModalViewRangeUiValidation，使用离屏输入框、按钮和局部 Enter 路由事件，检查小窗口布局、输入反馈与空结果禁用；不向用户桌面发送键盘事件。

0.77.23 使用 ModalViewHistory 记录联动图窗的频率范围，最多 32 步；连续轴变化间隔不超过 500 ms 时合并。显式应用／定位／重置和返回操作结束连续分组，重复范围不入栈。查看历史只在当前窗口内存在，同一输入重建图卡保留，新输入重置；返回通过原 LinkedFrequencyPlots 同步各图，不修改纵轴或源模型。ModalViewHistoryWorkflowTests 覆盖七种结果组合、精度、重复与连续操作、重置返回、草稿撤回、切换／移除、同工程重开、新输入清理和 CSV 一致；时钟可注入以确定性检查合并边界与容量。ModalViewerActionWorkflowTests 另外检查三个入口在导入取消和直接保存后无需额外输入即可恢复实际按钮。两项 WPF 入口调用 ModalViewHistoryUiValidation 检查实际按钮、Alt+Left 绑定、隐藏再显示、紧凑／宽窗口。全部使用生成工程与离屏窗口。

0.77.24 的 `ModalComparisonModel.VerticalView` 按通道标识与曲线分量保留显式纵轴缩放，幅相组合与独立幅值／相位共用分量键。只记录轴变化事件，不把默认自动范围固化；重建图卡前解除旧轴订阅，构造后恢复手动范围。同输入结果／叠加／形式切换保留，输入变化、空结果与释放清空；全局重置也清除隐藏曲线形式，轴自身重置仅清除对应分量。`ModalVerticalViewWorkflowTests` 覆盖七种结果组合、独立范围、旧轴释放、切换与移除、保存重开、CSV 原文一致及自动范围恢复。`ModalVerticalViewUiValidation` 由两套 WPF 回归调用，检查真实形式／结果选择器、叠加、隐藏返回与重置按钮，并渲染小／宽窗口；全部使用生成工程和离屏窗口。

0.77.25 的 `ModalPlotAxis` 共用于单条／共同结果、实模态图和已存单条曲线：依据范围量级与实际刻度步长选择必要有效位数（纵轴至少 4 位，频率轴至少 6 位，上限 17 位），保留本地绘图文化设置，不改频点或纵坐标。联动相位轴取消固定 180° 步长，使用自动刻度及紧凑间隔；默认范围仍为 ±180°。`UpdateOrdinateMargins` 按已存手动范围的格式化边界预估留白，所有图卡同步左边距，保持幅相对齐；重置缩放同时恢复默认留白。`ModalAxisWorkflowTests` 用实际 SVG 渲染后的刻度验证三类窄幅值及七种结果组合，并检查频率轴、曲线点不变、移除精修、保存重开和 CSV 原文一致。两套离屏 WPF 回归在 `ModalVerticalViewUiValidation` 内调用 `ModalAxisUiValidation`，检查小／宽窗口的相位刻度、长数字及幅相对齐。

0.77.26 在 `ModalComparisonWindow.Scroll` 统一维护图卡滚动位置，以通道标识和卡内相对偏移定位，不沿用重排前的像素偏移。只从本 ScrollViewer 的普通滚动更新位置，布局导致的范围变化不覆盖浏览位置；图卡更新、窗口尺寸或视口变化后合并一次 Loaded 优先级恢复，先完成布局再滚动，并在恢复期间忽略自身滚动事件。`ModalComparisonModel.InputIdentity` 使用输入指纹与频段；输入变化／空结果清空位置，窗口关闭后的排队回调通过加载状态和 DataContext 检查退出。`ModalViewerScrollWorkflowTests` 先复现三个输入路径未回顶部及矩阵列数切换丢失所看频响，再覆盖七种结果组合的形式切换、尺寸往返、主动滚回顶部、隐藏返回、保存重开、移除精修和 CSV 原文一致。两套离屏 WPF 检查调用 `ModalViewerScrollUiValidation`，操作真实曲线／结果选择器并渲染长测点标签的窄／宽窗口。

同轮截图检查补充复现了共同／矩阵图窗从精修结果打开另一输入后，结果选择框 SelectedIndex 为 -1 的问题。`QueueSelections` 统一在绑定更新后校正结果和模态两个选择框，通过 SetCurrentValue 设置当前集合内索引并保留原绑定；不存在结果时设为 -1。上述三路径输入切换测试与两套 UI 检查增加真实选择框和模型结果键的一致性验证，空工程清空选择。

0.77.27 的 `ResultTableFocus` 在当前模态变化、表格加载／显示及尺寸变化后合并一次 Loaded 优先级定位，读取当时的当前单元格，避免延迟回调定位旧行；未加载／隐藏／空表不滚动。只调整内部行列可见性，不获取键盘焦点或重置复制选区；无键盘焦点时截住内部行、单元格与滚动容器的 BringIntoView 冒泡，显式表格导航和键盘导航仍可滚动外层。共用 `CurrentModalRowHeader` 用小箭头区分查看模态与复制选区，比较实际行对象而非屏幕序号，支持排序和虚拟化。`ModalTableFocusWorkflowTests` 验证 24 行虚拟化、反向排序、卸载重载、连续切换、空选择及外层滚动保持；原有 `ModalTableReturnWorkflowTests` 在七种结果组合中追加可见性和唯一标记检查，覆盖结果移除、保存重开、复制和 CSV 一致性。两套离屏 WPF 回归在 `ModalTableReturnUiValidation` 中追加 14 阶显示样例与窄窗口检查；该样例仅用于显示测试，不作为识别准确度证据。

参数表的最大高度同时限制在最近外层滚动视口内，上限仍为原有 210／300 DIP；至少保留 100 DIP 以容纳表头和一行。加载时订阅视口高度变化，卸载时解除，重新加载重新定位祖先；外层范围变化不会反复触发高度调整。此处理避免极窄窗口中工具栏换行后，表格本身比剩余空间更高。

两张参数表冻结第一列，并显式保留编号列 52／60 DIP 最小宽度，避免星号列分配挤窄固定列后编号消失。WPF 检查实际横向滚动到右端，核对冻结状态、单元格位置及编号文字仍完整落在单元格内；不能仅凭 `FrozenColumnCount` 已设置判定可读。

0.77.28 的 `ResultTableSort.Sort` 仅在用户排序操作中保存单元格的行对象与列引用，完成视图刷新后重新构造 `DataGridCellInfo`；不能重用含旧行索引的单元格结构。恢复只接受同一实例的仍存在行和可见列，不将选区缓存到下一套结果；整行选择表保留原行为。`ResultTableCopy` 在选区变化时清除旧状态提示。七种结果组合通过实际表头排序检查选中数据不变，并继续覆盖结果切换、移除、保存重开、CSV 一致；共同分量表增加同样检查。`ModalTableSelectionWorkflowTests` 覆盖未显示行、非连续选区、多列排序、列重排／隐藏、完整精度与空白单元格、主动清空、等值新对象替换及复制命令可用性。两套 WPF 入口在 `ModalTableSortUiValidation` 中检查实际表头操作、复制文本、状态和窄／宽窗口，不调用系统剪贴板。

0.78.16 将主分析页与联动图窗的手动纵轴状态集中到 `ModalVerticalViews`，按输入、频响项和曲线量分别保留。默认自动范围不写入状态，残差始终使用独立的幅值键；重建前解除旧轴订阅，输入变化清空。单轴重置只清对应键，视图重置清理隐藏形式与通道。重开工程时先保存会话范围，恢复后仅在最终输入一致时回填，不增加工程字段。`ModalPageZoomWorkflowTests` 覆盖十种结果／路径组合、曲线与通道切换、精修移除、CSV 一致、重开与重置；多方法重开检查同步增加纵轴断言。两套 WPF 入口通过 `ModalPageZoomUiValidation` 检查实际选择器和按钮。证据见 [0.78.16 检查](algorithms/evidence/modal-page-zoom-20261203.json)。

## 工作区配置

0.78.24 的敲击四项识别参数、响应索引和排除原因增加同值保护，不清结果、不标记草稿更改；已经排除且规范化原因相同的候选不重复执行排除，原因改变后仍需重新计算 H1 以保存新的复核来源。`BandSelectionError` 是不写入草稿的就近提示，过小框选保持频段和 H1，手动更改边界、有效框选、重置频段或新结果清除它，不覆盖其他操作错误。`SignalReviewFeedbackWorkflowTests` 覆盖同值与实际变更、按钮状态、四张图的选频反馈、保存重开和结果保持；`OfflineValidation --review-feedback` 使用生成数据和实际主窗口检查 1200×820／760×600，框选通过同一处理方法验证，不操作设备或系统剪贴板。隐藏的区段对比兼容入口不在本轮修改范围。

同轮截图检查发现 OxyPlot 默认按绘图区高度裁剪纵轴标题，短图中 H1 和 PSD 的单位会消失。两种 H1 入口及力／响应谱纵轴使用 `ClipTitle=false`，保留原完整物理量文字与单位，不变更数值和范围；力谱下限注释向线上方对齐。宽窄截图继续检查完整单位、注释和可用图表空间。

0.78.23 的敲击识别、波形预览和 H1 计算返回本次操作的成功状态，`SignalTransferView` 只在成功且 DataContext 仍为原编辑对象时更新草稿页签。取消／失败保留旧结果，不再用旧集合或旧 Plot 非空判断完成。编辑器的临时 `HasOperationNotice` 保证重要提示在已有 H1 时仍可见；开始下一次操作及成功发布结果通过普通 Message 清除提示标记，工程格式不变。“保留频响”的失败也走相同提示入口。底部文字支持换行和最多 80 DIP 的滚动区。`SignalTransferInteractionWorkflowTests` 覆盖实际按钮取消、指纹不一致故障注入、重试、H1 结果保持、工程容量上限、成功页签绑定与保存重开；`OfflineValidation --transfer-interaction` 检查 1200×820／760×600 主窗口，无真实设备或剪贴板访问。

同轮实际窗口复现了接受／排除候选后不可变列表重建使下拉框空白的问题。候选列表在绑定更新后按当前编辑对象的候选索引校正选项，保持原绑定；卸载时解除订阅，排队回调不使用旧编辑对象。`ImpactIndex` 同值赋值不再清波形，避免显示校正成为一次分析修改。新增首／末候选、批量接受、单次排除／接受、切换候选、清空和重新识别检查。

0.78.21 的信号后处理频谱复用已有 `FrequencyPlotViewport`，按同一 `SignalAnalysisResult` 在谱型切换时保留频率范围；提交新结果、失效输入及释放记录时解绑并清空。保留既有时域行为及工程查看状态恢复，不更改共享组件。`SignalSpectrumViewportWorkflowTests` 覆盖三种实际谱型选择器、完整谱值与单位、纵轴自动范围、时域独立性、峰值定位、重算、换记录、失败打开、保存重开与 CSV 不变。`OfflineValidation --signal-spectrum-viewport` 验证真实主窗口的选择器和重置入口，渲染宽窄窗口，不调用硬件。

0.78.22 的 `SignalOutputPath` 共用于信号后处理六种输出，在现有异常处理范围内完成路径规范化、当前工程／所有工程记录保护及扩展名检查。失败更新状态栏为“未保存”并保留现有分析结果；未知输出类型不再落入默认频谱导出。继续使用存储层原子写入。`SignalOutputWorkflowTests` 覆盖六种输出、原始记录和工程哈希、无效路径、错误扩展名、目标占用、临时文件清理、重试、计算前保存方案及重开工程。`OfflineValidation --signal-output` 使用实际主窗口检查错误可见性、按钮恢复、宽窄布局和重试，不自动操作原生文件选择框，不访问硬件、实测记录或剪贴板。

实际窗口检查还发现全局 `HasError` 会强制展开并禁用“记录详情”开关。后处理现在只根据记录中断、工作区只读、待定位方案自动显示详情；一般错误交给已有顶部错误栏，保留用户展开／收起选择。新增两种展开状态和中断记录回归，宽窄截图验证导出错误不再挤占无关详情区域。

0.78.20 的信号统计、原始电压质量与旧敲击谱表复用 `ResultTableSort` 和 `ResultTableCopy`；`SignalStatisticRow` 分离原始数值、显示格式和数值排序键，计数保留整数类型用于复制。`SignalResultTableWorkflowTests` 检查实际表头排序、完整精度、空白相干、列重排、参数失效、保存重开及导出不变。离屏检查入口为 `OfflineValidation --signal-result-tables`，使用生成信号，验证 760×600／1200×820 主窗口及复制命令可用性，不写系统剪贴板。详见 [0.78.20 检查](algorithms/evidence/signal-result-tables-20261204.json)。

0.78.19 的 `FrequencyPlotViewport` 统一导入 FRF、连续/已保存 H1 及旧敲击谱的横轴查看范围。按输入身份保留显式缩放，重建前解绑旧轴；曲线形式和响应切换保留横轴，新输入或明确应用频段清空查看状态。纵轴仍由对应物理量绘图，分析频段不随鼠标缩放修改。`FrequencyViewportWorkflowTests` 覆盖曲线/响应切换、旧轴隔离、重置、草稿恢复及新输入；离屏检查入口 `OfflineValidation --frequency-viewport` 使用实际主窗口、生成数据和 760×600／1200×820 截图，不调用硬件。导入流程重新应用频段时只清除旧查看状态，不对尚未初始化的旧轴执行重置。

使用根目录 `ModalTesting.code-workspace`。共享设置位于 `.vscode`，采用相对路径，便于迁移到其他电脑。仓库文本格式由 `.editorconfig` 和 `.gitattributes` 控制。

“终端 → 运行任务”提供环境检查、Debug 编译、Debug 重建、Release 编译、测试、直接运行与 Git 状态。`Ctrl+Shift+B` 默认编译 Debug；测试任务使用独立输出和缓存，避免干扰 F5。

## 当前环境

本机已安装并确认：

| 工具 | 版本 | 用途 |
| --- | --- | --- |
| .NET SDK x64 | 10.0.403 | 构建与调试 |
| .NET / Windows Desktop Runtime | 10.0.14 | 运行 WPF 程序 |
| VS Code | 1.145.0 | 编辑与调试（重启时完成原有待更新版本） |
| C# Dev Kit | 3.40.215 | C# 工程支持 |
| C# 扩展 | 2.160.4 | C# 语言与调试支持 |
| .NET Install Tool | 3.2.0 | 扩展运行时管理 |
| Git | 2.45.2 | 版本管理 |
| Python | 3.14.4 | 开发辅助脚本，非应用运行依赖 |

环境检查使用 Python 标准库，不需要额外安装依赖；因此不依赖本机 PowerShell 的脚本执行策略。

`global.json` 固定 SDK 10.0.403，并允许同一功能带的后续补丁。Desktop 目标为 `net10.0-windows`，四个类库为 `net10.0`。通用编译属性位于 `Directory.Build.props`。

图表采用 [OxyPlot.Wpf 2.2.0](https://www.nuget.org/packages/OxyPlot.Wpf/2.2.0)，仅 Desktop 引用；Core、Storage 和 Numerics 无第三方运行时依赖。测试使用 xUnit。各项目 `packages.lock.json` 纳入版本管理，复核依赖可执行 `dotnet restore ModalTesting.sln --locked-mode`。

采集设备已确定为 NI USB-4431。本机 NI-DAQmx 26.8.0 已安装，独立的 .NET 10 x64 探针已通过 C API 完成设备查询与官方自检，见[硬件接入记录](hardware/ni-usb-4431.md)。0.8.0 在 Acquisition 中加入 Windows x64 的 C API 电压适配层，原生边界可替换，自动测试不加载 NI 驱动。设备枚举按用户点击触发，启动程序不自动创建采集任务。实机验收仍待完成，见[电压接入说明](hardware/voltage-acquisition.md)。NI 安装包与缓存位置见[缓存迁移说明](hardware/ni-cache-migration.md)。

## 在新电脑配置

使用 Windows，安装 Git、VS Code 和官方 .NET 10 SDK。SDK 安装渠道示例：

```powershell
winget install --id Microsoft.DotNet.SDK.10 --exact --source winget
code --install-extension ms-dotnettools.csdevkit
```

如果渠道最新 SDK 不在 10.0.4xx 功能带，另行安装 `global.json` 指定的 SDK，或在验证兼容后统一升级仓库 SDK 策略，不要仅删除版本限制。

安装 SDK 后，保存其他工作并完全退出所有 VS Code 窗口，再重新打开本工作区。仅重新加载窗口可能仍保留安装前的 PATH。构建任务使用 `${env:ProgramFiles}/dotnet/dotnet.exe`；如果 SDK 使用自定义位置，应相应调整本机任务配置。

## 编译与运行

在根目录执行：

```powershell
dotnet --version
dotnet build ModalTesting.sln --configuration Debug
dotnet build ModalTesting.sln --configuration Release
dotnet test ModalTesting.sln --configuration Debug --artifacts-path artifacts/isolated-build
dotnet run --project src/ModalTesting.Desktop --configuration Debug
```

当前 0.17.0 通过统一“模态分析”页面提供单/多模态拟合，支持 FRF/CMP 导入、单位确认、单/双模态模拟与回放、平均 H1 与相干、单模态和 2—4 阶联合拟合、候选初值推荐及四次扰动检查，以及图表/残差/来源、工程保存重开和 FRF/CSV 导出。保留独立 USB-4431 电压页；格式版本 10 兼容读取版本 1—9。新增多测点共同频率/阻尼、同轴相对实振型和逐点重构，见[共同模态](user-guide/shared-modal-fitting.md)。后台操作可取消，失败保留已有完整数据。支持显式结构连线与同轴振型显示/动画；完整自动选阶、多轴完整振型、真实传感器接入和实机验收仍待完成。

## 断点调试

1. 打开 `src/ModalTesting.Desktop/MainWindow.xaml.cs`。
2. 在 `InitializeComponent();` 行按 `F9` 设置断点。
3. 按 `F5`，选择“模态测试: 桌面调试”。预启动任务会先编译。
4. 命中断点后，`F10` 单步，`F5` 继续，`Shift+F5` 停止调试。

配置使用 C# 扩展的 `coreclr` 调试器。若提示找不到 SDK，先确认重新打开后的终端中 `dotnet --version` 正常；不要把 SDK 路径错误当作项目编译错误。

若出现 `CS2001`，路径指向 `obj/.../*.g.cs`，它是 WPF 根据 XAML 生成的文件，不应手工创建或加入 Git。在停止本项目正在进行的构建、保存并结束本项目调试后，运行“项目: 重建 Debug”，或执行 `dotnet build ModalTesting.sln --configuration Debug --no-incremental`，重新生成缓存。F5 继续使用原有 Debug 输出路径。

2026-11-05 的修复及隔离验证记录见 [F5 构建验收](build-validation.md)。

## 验证范围

现有五个测试项目共 589 项：Core 111、Storage 265、Numerics 64、Acquisition 47、Integration 102。覆盖导入、单位、拟合、采集/回放、独立 DFT/能量/相位/相干、原始电压适配层替身、H1 转换、自动候选/扰动检查、保存及来源失效。集成测试引用 WPF Desktop，需 Windows；包含 ViewModel、图表、STA 窗口和绑定，不等同于鼠标/文件对话框 GUI 或硬件验收。统一入口证据见[统一分析验收](requirements/unified-modal-analysis.md)，导出证据见[结果导出验收](requirements/result-export.md)，硬件基础见[电压接入验收](requirements/hardware-voltage.md)，历史阶段保留各自版本的测试计数。

从项目根目录运行 `dotnet run --project tools/validation/OfflineValidation --configuration Release --artifacts-path artifacts/isolated-build` 可自动完成固定样例和双模态时域流程、保存重开及 WPF 离屏渲染，产物在 `artifacts/validation/assistant/`。此工具不操作已有窗口。

自动验证统一使用 `--artifacts-path artifacts/isolated-build`，同时隔离各项目的 `bin` 和 `obj`，依赖还原也写入该目录。首次切换目录时不要添加 `--no-restore`；同一验证目录的构建按顺序运行。VS Code 的“项目: 测试”已使用这个参数。目录规则见 [.NET 官方说明](https://learn.microsoft.com/en-us/dotnet/core/sdk/artifacts-output)。

此前 0.10.0—0.12.0 的 Debug 检查只指定 `-p:OutputPath=bin/.../Debug/`，仍共用正常 `obj`，生成文件清单中因此混入多套输出。这些历史命令不再作为后续验证方式；不要仅修改 `OutputPath` 来绕过运行中程序的文件占用。

0.12.0 的离线工具追加 FRF/CSV 导出；再运行 `python tools/validation/check_export_files.py` 独立读取检查全部输出。导出不是工程保存，格式继续使用版本 7。该阶段原始验收的 Debug 输出为 `bin/ExportValidation/Debug/`，Release 使用正常输出目录；后续检查采用上述隔离方式。

`bin`、`obj`、`artifacts` 内的验证缓存和报告均排除在 Git 外；不要提交 SDK、扩展或编译产物。阶段检查记录见 [基础工程验收](bootstrap-validation.md)与 [FRF 导入验收](requirements/frf-import.md)。

VS Code 的 C# 能力与扩展说明见 [官方文档](https://code.visualstudio.com/docs/languages/csharp)。工作区配置方式见 [工作区说明](https://code.visualstudio.com/docs/editing/workspaces/workspaces)。

## 提交与验证

0.26.0 增加[免安装发布工具](../tools/packaging/README.md)。正式包从干净的已提交源码构建，使用 `artifacts/package-build` 与独立 win-x64 锁文件，不修改 F5 的 `bin/obj`；包含随包运行时和解压启动检查。30 分钟实时录制验证见[验证工具](../tools/validation/README.md)。长时间运行的验证进程占用其输出文件时，应使用其他独立目录开展构建，不重建该进程所在目录。

- 在本地按完整的小功能提交，提交前检查变更和对应验证结果。
- 普通算法和格式验证应能在没有硬件的环境执行。
- 真实设备测试显式启动，并记录设备、通道、灵敏度和采样参数。
- 提交源码、规格和固定小样本；原始实验及生成文件另行备份。
- 默认分支为 `main`。远程仓库地址在明确托管位置后设置。

初始目录说明不作为实现完成证据；验收文档应记录实际通过的检查。

0.14.0 多测点集合、五点合成输入、符号/方向/点序/结果归属、全部旧版本迁移与实际选择器绑定证据见[多测点验收](requirements/multi-point-projects.md)。

0.15.0 的固定参考共同拟合、方向归一化、节点与相位偏差、v9 保存/失效和实际 WPF 页面证据见[共同模态验收](requirements/shared-modal-fitting.md)。同一离线工具生成 `artifacts/validation/shared-modal/`；独立导出检查目前覆盖 29 个文件。

0.16.0 [结构振型验收](requirements/structure-animation.md)沿用同一离线工具及 Python 检查入口，新增 `artifacts/validation/structure/` 示例和画面；所有单元测试使用隔离构建目录，最后单独验证正常 F5 构建。

0.17.0 [报告与图表验收](requirements/analysis-report.md)增加 PDFsharp-WPF 6.2.4（已锁定）。普通运行不需要 PDF 打印机、浏览器、Python 或 Office；PDF 中文字体使用本机 SimHei，科学符号使用 Arial 回退。独立 PDF 检查见 `tools/validation/check_report_files.py`，证据位于 `artifacts/validation/reports/`。
