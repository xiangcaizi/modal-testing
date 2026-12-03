# FRF / CSV 结果导出（0.66.0）

0.75：共同参数 CSV 增加实际频率／阻尼上下限及各自边界状态。各共同结果 CSV 附本次初值来源、迭代次数、独立停止原因、初始／最终目标误差，算法号取自已保存数据。目标误差为相对误差（非百分数）：复数精修为当前权重的联合误差，耦合实模态为整矩阵误差。旧耦合结果未保存初始目标，留空。原重构无搜索设置，相关列留空。

0.74：共同模态常规导出使用当前结果快照，提供中文／英文 CSV：共同参数、全部频响实测／拟合／残差、逐频响极点留数与残余项、相对／参与分量。耦合实模态参数同时包含每阶参考自由度和所有参与分量。共享单参考曲线保留测量方向；多参考矩阵按正坐标输出，表内注明。诊断导出保留旧格式，并明确原扫描／精修前后含义。

0.67：新增 `AdvancedModes / DynamicsParameters、DynamicsComparison、DynamicsPackage`，显式 `ResultSelection=Original/Refinement`，CSV 或 ZIP；详见[动力学模型包](dynamics-model.md)。旧格式保持不变，收进诊断导出。

0.66：单响应高级结果的 `algorithm` 记录当前导出实际算法（LSCF、VF 或精修）；采用状态字段附加 `identification_algorithm`，即使导出精修参数也保留候选识别方法。VF 扫描的 `effective_rank` 留空，追加 `vf_iterations/vf_best_iteration/vf_relocation_rank/vf_residue_rank/vf_rational_relative_error/vf_flipped_roots`。有理模型误差不是过滤后模态重构误差，不据此自动采用。

0.65 增加 `AdvancedModes / CurrentParameters`：CSV 每个当前采用模态一行。结果表和该导出使用同一参数集合；`result_origin` 区分 `original-reconstruction` 与 `adopted-refinement`，不因仅计算了精修而自动采用。

列包括测量身份、输入来源与指纹、实际算法、频段、`mode_number`、`pole_key`、`source_order`、`frequency_hz`、`damping_ratio`、`damping_percent`、`residue_real_m_per_n_s`、`residue_imaginary_m_per_n_s`、高低频残余项及相对误差，并携带精修采用状态。来源阶次是稳定图选择来源，不是物理模态编号；精修不重新赋予跨阶稳定性。单位固定在列名中，阻尼比例和百分数分别输出。只改变勾选尚未重算时仍导出已计算参数。

原 `Parameters` 仍表示原扫描重构参数，`RefinementParameters` 仍保留精修前后和复核依据。新导出只适用于单响应高级识别，不改变其他来源、历史版本导出或工程格式。

0.60 单响应扫描、原参数/重构和精修 CSV 增加 `refinement_available/refinement_adopted/default_result_origin/refinement_adoption_eligible/refinement_adoption_reason`。默认来源为 `scan-only/original-reconstruction/adopted-refinement`；明确选择的原重构或精修文件继续输出所选内容，不能把默认来源字段误当作该文件的数据类型。精修参数仍包含前后两组值及原有 `review_*`。历史 A/B 参数/曲线按保存采用状态取值，CSV 同时记录采用标志和实际来源；原精修文件随时可单独导出，未采用不删除数据。

0.54 增加单响应命名版本的曲线/候选对照 CSV（`ResultExport.SingleVersions.cs`）。元数据包括两侧版本 ID/名称/方法/频段、科学输入标识及算法、频响项 ID、来源单位、SI 输出单位 m/N、H1 指纹与实际推荐规则。曲线包含输入/A/B 复数值、复残差及残差幅值，`a_available/b_available` 为 false 时该侧结果留空，禁止外推。候选表包含所有逐阶候选的 A/B 状态、已提交选择、变化标志及完整理由，不受界面“仅看变化”影响；不同扫描或逐阶估计不一致拒绝自动对照。参数对照仍采用人工指定键；输入不符不计算差值。

0.53 单响应高级识别的完整扫描和原参数 CSV 增加 `candidate_*` 质量字段，包含实际已应用策略、来源、逐阶/局部误差、噪声比、分辨率/覆盖、推荐连续次数、留数/残余项及固定门槛。草稿不改变导出；旧扫描未评估值留空。单响应不输出响应间 MAC，精修后 `review_*` 与候选复核分开。详见[单响应候选算法](../algorithms/single-candidate-review.md)。

实现位于 `Storage/Exports/ResultExport.cs` 和 `ResultExportWriter.cs`。输入是不可变 `ModalProject` 快照，导出不修改工程，不重新拟合、不重算谱、不推断模态质量/刚度参数。当前工程格式为 33，普通导出使用选中频响项；共同模态使用所有参与项；命名版本导出使用保存的历史快照。

## 来源和内容

| source_kind | 来源 | 可导出内容 |
| --- | --- | --- |
| ImportedFrf | 导入 FRF 的 SI 数据 | 曲线 |
| ImpactH1 | 历史敲击 H1，加速度/力 | 曲线、相干及可用性 |
| ContinuousH1 / RecordedImpactH1 | 连续记录 / 敲击分段 H1 | 原始加速度/力 H1，或转换后的位移/力频响；两者均保留可用相干 |
| ContinuousH1Fit / RecordedImpactH1Fit | 新流程 H1 的拟合结果 | 拟合曲线、比较、参数及适用的稳定性检查 |
| ImportedFit | 导入 FRF 的单模态拟合 | 拟合曲线、输入/拟合/残差比较、参数 |
| ImpactFit | 敲击 H1 转换后的单模态拟合 | 拟合曲线、比较、参数 |
| JointFit | 当前联合拟合，来源可以是导入 FRF 或转换 H1 | 拟合曲线、比较、参数；若存在检查则可导出检查摘要 |

导入 CMP 的参考参数不在这些拟合导出中。CSV 暂不支持作为本软件输入；可由标准 CSV 读取器读取。FRF 可重新导入本软件，未在 CutPro 等第三方程序中完成兼容性验收。

## FRF

沿用 [FRF 三列规范](frf.md)：每行频率、实部、虚部，首行仍为数据，附加 `Freq Hz Real 单位 Imag 单位`。始终输出明确单位；采用 UTF-8 无 BOM、CRLF、InvariantCulture `G17`。单位 `μm/N` 写作 `um/N`，`m/s²/N` 写作 `m/s^2/N`，均可被现有读取器识别。

只接受曲线，2—200000 点。原始 FRF/H1 默认全频段，可指定输入内的选区；不跟随显示缩放。拟合曲线只输出其已提交的完整拟合频段，不外推。H1 选区有任意无效频点则拒绝 FRF，不补零、不插值、不丢行；可改选连续有效段或 CSV。

FRF 仅保存曲线和单位，不保留参数、来源指纹、质量提示、相干或检查记录。需要这些内容时使用 CSV 或 `.mtproj`。

## CSV 约定

UTF-8 BOM、CRLF、逗号分隔，独立表头且所有数据行列数一致。数值采用 `G17` 和小数点；布尔值为 `true/false`；空值为空单元格。文本统一双引号包围，内部双引号加倍，换行保持在引号内，遵循 [RFC 4180 的字段转义约定](https://www.rfc-editor.org/rfc/rfc4180.html)。不增加 `sep=` 行或混合元数据注释段。

外部文本可能在表格程序中被解释为公式，见 [OWASP CSV Injection](https://owasp.org/www-community/attacks/CSV_Injection)。跳过前导空白/控制/格式字符后若以 `= + - @` 或相应全角字符起始，或首字符是控制字符，导出时添加单引号作为文本前缀；不会删除原文。数值负号不受影响。该处理不构成对所有表格软件行为的保证。

所有 CSV 每行包含相同的来源列：

`schema` 固定 `modal-result-export-v2`；`source_kind`；`source`；`input_fingerprint`；`algorithm`；`conversion`；`response_unit`；`band_minimum_hz`；`band_maximum_hz`；`average_count`；`warnings`。

0.14.0 追加 `measurement_id/measurement_name`、`response_point/response_direction/response_x_m/response_y_m/response_z_m` 和 `excitation_point/excitation_direction/excitation_x_m/excitation_y_m/excitation_z_m`。坐标单位 m，未知值为空；方向使用 Unknown/PositiveX/NegativeX/PositiveY/NegativeY/PositiveZ/NegativeZ。这些字段只记录已应用的测点信息，不改变曲线符号。旧 CSV v1 不含这些关联字段，程序不提供 CSV 导入。

- `algorithm` 为 `imported-frf`、`impact-h1-v1`、`isolated-receptance-v1` 或 `joint-receptance-v1`。转换 H1 的拟合附 `accelerance-to-receptance-v1`；原始 H1 不做积分。
- 原始 FRF 指纹覆盖导出方案标识、源名称/单位/单位来源和完整 SI 频率/复数数据；原始 H1 指纹覆盖方案标识、谱算法、原记录/处理指纹和所有谱密度。联合和敲击单模态复用已有来源指纹。指纹用于来源比对，不是签名，也不是导出文件校验和。
- 质量提示合并拟合和源谱警告；联合检查未通过时加“扰动检查需复核”。`average_count` 只在源谱存在时有值。
- 曲线和比较允许选择相同物理量的受支持单位；所有 SI 实部、虚部统一除以目标单位因子，拒绝溢出/下溢。模态参数始终按列名固定单位，柔度和背景为 m/N。

| 内容 | 额外列 |
| --- | --- |
| 曲线 | frequency_hz, real, imaginary, magnitude, phase_deg, coherence, availability |
| 比较 | frequency_hz, measured_real, measured_imaginary, fitted_real, fitted_imaginary, residual_real, residual_imaginary, residual_magnitude |
| 参数 | mode_number, frequency_hz, damping_ratio, damping_percent, static_compliance_m_per_n, initial_frequency_hz, background_real_m_per_n, background_imaginary_m_per_n, relative_error_percent, variation_error_percent, assessment |
| 检查摘要 | trial, trial_minimum_hz, trial_maximum_hz, initial_frequencies_hz, frequency_change_percent, damping_change_percent, compliance_change_percent, common_band_error_percent, passed, detail, automatic_seeds |

H1 无效时保留频率行，实部/虚部/幅值/相位/相干为空，并写明“力谱不足”；单次平均的相干也为空。新流程位移/力输入曲线从来源谱逐频率匹配相干；单独导入 FRF 和拟合曲线的相干留空，不插值或推算。原始 H1 的 conversion 留空，位移/力使用 accelerance-to-receptance 转换标识；物理量以 response_unit 为准。SignalH1 导出复用完整来源谱指纹，默认保留完整频率范围，包括缺口。零复数相位为空；不会输出 NaN。比较残差为输入减拟合，在对应频点计算。单模态参数没有人工初值字段，留空；不输出推断的质量、刚度或振型。

检查摘要严格四行，失败的变化指标留空，保留失败原因；初值列表用分号分隔。每次拟合的完整模型仍保存在工程中，不在此摘要展开。

## 0.78.1 共同模态振型命名

当前共同结果的 `CommonParameters` 同时输出频率、阻尼和所测自由度的归一化振型；实模态另输出可确定的配套 m/c/k。中文方向列明确为“振型分量 φ · …”，复数结果为“振型实部 φ · … / 振型虚部 φ · …”；既有英文 `phi …`、`phi_real …`、`phi_imaginary …` 保持。

`CommonShapes` 每个模态×响应自由度一行，输出全部模态，不受当前查看阶数或表格选择限制。既有英文 `component_real`、`component_imaginary`、`component_magnitude`、`component_phase_deg` 保持；中文名称明确标出振型 φ。末尾追加 `shape_kind`、`coordinates`、`normalization`（中文“振型类型”“坐标约定”“归一化说明”）。无量纲 φ 使用正坐标，并注明仅覆盖已测自由度；未测点不补零。实模态虚部为零，复数结果不冒充质量归一化振型。

新版只修改中文表头并追加说明列，不更改数值、归一化算法或已有文件。按中文列名读取的程序需更新映射；CSV 仍不能代替完整工程。操作见[振型输出说明](../user-guide/mode-shape-output.md)。

## 文件写入

扩展名必须匹配 `.frf` / `.csv`。先在同目录唯一临时文件中完整写入和刷新，再移动或替换目标；失败/取消不先删除或截断原目标。默认不覆盖已有文件，界面通过系统保存窗口的覆盖提示确认。提交后不再把迟到的取消报告为“原文件未变”。

导出最多 64 MiB，单个来源/提示文本最多 16000 字符；CSV 写入过程中周期检查大小，超限清理临时文件。未完成断电、网络共享及第三方表格软件的实机验证。

## 0.15.0 共同模态 CSV

共同模态使用独立 schema `shared-modal-export-v1`，逐测量导出的 `modal-result-export-v2` 不变。来源为工程级 `SharedModes`；仅允许 `Parameters`、`Shapes`、`Comparison` 的 CSV，不接受另选单位或裁剪频段。

公共字段保留算法、输入指纹、原始来源类型、归一化标识、参考声明、响应轴、频段、测点数、总误差/提示与激励编号/方向/坐标。参数表每阶一行，包含频率、阻尼、初值和锚点 ID。振型表每点每阶一行，包含测量身份/来源/响应几何、逐点误差、复背景、原始系数、正轴修正系数、相对分量及锚点。比较表每点每频率一行，含输入、拟合、残差的实/虚部。

频率 Hz，阻尼比无量纲，百分数列以 `_percent` 标注，坐标 m，系数/背景/曲线 m/N，相对振型无量纲。零响应点不可用的相对误差留空，节点分量保留数值零。沿用 CSV 转义、文本公式防护、64 MiB 上限及原子写入；不宣称兼容外部 CMP 或完整振型模型。

## 0.43.0 高级共享极点 CSV

来源 `AdvancedSharedModes` 使用 `simo-lscf-equal-channel-lsfd-v1` 识别算法。支持已提交频段的扫描、参数、曲线、残差比较和相对复分量；另有至少重构两个极点后才可用的 `ModePairs`（已选模态可分辨性）表。该表不适用于原有局部共同拟合或单响应结果。

- 扫描表追加 `consistency_algorithm`、实际应用的 `minimum_mac` / `maximum_order_error`、等通道复 MAC、联合连续次数、有效响应数、本阶最大通道相对误差、联合通过状态与原因；同时保存各阶各响应的复留数及上下残余项，便于复核。
- 参数表追加所选极点的联合稳定推荐状态和依据。旧工程尚未检查响应一致性时，相应数值留空，并明确写出“尚未计算响应一致性”。导出不会触发补算。
- 可分辨性表逐对输出极点键、频率、间距、间距与半宽和之比、等通道复 MAC 和提示，同时保留来源指纹、参与测量 ID / 名称、识别算法及一致性算法。它比较已提交的重构；高 MAC 不等于同一模态，低 MAC 也不保证近频可分辨。

一致性算法标识为 `equal-channel-complex-mac-lsfd-v1`。误差阈值及相对误差列为无量纲比例（0.10 表示 10%），MAC 为 0—1；未计算或不可用时留空。逐阶参数及全部设置的可恢复版本以 `.mtproj` 为准，CSV 不提供导入。


## 0.44.0 CMIF CSV

来源 `Cmif` 仅导出已计算频段的 CSV 曲线，不能作为普通复 FRF 文件或 PDF 报告。列包括算法、输入指纹、响应/参考自由度、行优先排列的频响项 ID/名称、选段、frequency_hz、singular_index、sigma_m_per_n、sigma_squared_m2_per_n2、sigma_over_first、normalization 和 warning。索引从 1 开始，仅表示逐频率降序排列；首奇异值为零时比值留空。SI 奇异值及其平方单位分别为 m/N 和 (m/N)²，所有零值保留；不允许另选单位或在导出时重裁剪。

## 0.46.0 多参考 pLSCF CSV

来源 `PolyreferenceModes` 使用已计算频段的正轴 SI 位移/力矩阵；仅 CSV，不允许导出时重裁范围或另选单位。四种内容共用算法、输入指纹、实际频段/次数/所有稳定门槛、参考秩比、响应/参考自由度、规范行优先的频响项 ID/名称/原始来源与质量警示。

- `Stability`：每个极点×参考一行；失败或无候选的次数仍输出一行。包含次数、伴随维度、有效秩、方程误差/失败原因、极点键、频率 Hz、阻尼比、前次编号、频率/阻尼变化比例、参与 MAC、连续次数、重复簇、特征对残差、已重构标识及参考参与实/虚部。
- `Parameters`：每个所选极点×矩阵组合一行，含频率、阻尼比/百分数、稳定证据、组合身份、参考参与、复留数（m/(N·s)）、上下残余项（m/N、m/(N·s²)）及逐格相对误差百分数。
- `Comparison`：每组合×频率一行，包含正轴 SI 输入、重构与复数残差的实/虚部（m/N）、逐格相对误差百分数。
- `Shapes`：每个所选极点×响应一行，包含无量纲相对复分量、幅值和相位（度）、重复簇提示。每阶最大输出分量归一为 1+0i，不是质量归一化振型，重复簇单个分量不保证唯一。

后三种仅在重构后可用；导出使用已提交选择，不使用待重构复选框。不可用的比较值/全零输入格的相对误差留空，数值零不删除。沿用文本公式防护、64 MiB 限制和原子写入。CSV 不提供回读，完整恢复使用工程 v24。

## 0.47 命名版本 CSV

历史版本可按原算法的四类 CSV 导出，始终使用快照输入与结果。A/B 对照另输出版本名称/ID、输入摘要、方法、各自频段、条件说明、人工候选键/频率/阻尼，以及逐测量 ID 的误差百分数。频率差为 Hz，阻尼差及误差差为百分点，方向均为 B−A。

仅当输入标识一致且两侧均选定已重构候选时输出频率和阻尼差；误差差还须两侧频段相同且误差均可用。未选候选、未重构、全零输入或不可比项目相应留空。没有最近频率自动匹配，也不据此认定物理模态同一性。沿用 CSV 文本转义/公式防护、64 MiB 上限和原子写入。

## 0.48 重复组证据

pLSCF 完整扫描 CSV 追加 `group_algorithm`、`group_distance_tolerance`、`group_rank_tolerance`、`group_key`、`group_members`、`group_rank`、`group_previous`、`group_frequency_change`、`group_damping_change`、`group_mean_subspace_overlap`、`group_parameter_transitions`、`group_stable_transitions`、`group_recommended`、`group_reason`。每个参与分量行重复所属组依据，无组或证据不可用时对应列为空；满参考空间相似度不输出伪造的 1。

A/B 对照 CSV 追加 `input_identity_algorithm`。0.48 使用名称无关的科学输入标识 v2，旧 v1 标识串不能跨算法直接比较。版本 ID 与原快照保留。

## 0.52 单响应精修 CSV

`AdvancedModes` 增加 `RefinementParameters` 和 `RefinementComparison`，CSV 使用保存的扫描频段与 SI 单位。算法为 `siso-variable-projection-log-poles-h1-diagonal-v1`，携带输入/H1 来源指纹、实际测量 ID、权重与停止原因、前后误差和参数或逐频点曲线。`review_*` 字段与共享精修同义，但复核算法为单响应标识、支持响应数为 1、整段误差门槛为 0.05；不声称多响应一致性。原扫描和原重构导出不因精修而改写。

## 0.51 精修后复核 CSV

0.51 的 `RefinementParameters` CSV 追加独立前缀 `review_*`：复核算法、固定 `same-data-not-independent-validation` 范围声明、状态、频率变化百分比/阻尼变化百分点、共同窗口/频点/覆盖/前后带宽、逐响应前后局部误差和残差/模态噪声比、局部增加提示、不可用原因、标准差下限/应用点数/有效平均数与固定门槛。原 `algorithm` 仍表示精修算法，`review_algorithm` 表示派生复核。当前和命名版本都从其已保存结果导出，空噪声指标留空，不冒充零。

## 0.50 候选复核 CSV

0.50 在共享 LSCF 的扫描和所选参数 CSV 追加候选复核列：`candidate_review_algorithm`、`candidate_noise_assumptions_confirmed`、`candidate_status`、`candidate_recommended`、跨阶/推荐连续数、整段质量、带宽/窗口覆盖、局部频段/频点数、逐响应原始误差、模态/噪声 RMS、残差/噪声 RMS、不可用原因、噪声标准差下限/应用点数/有效平均数及固定数值门槛。命名版本使用其保存策略导出，不采用当前草稿。旧结果没有候选复核时这些列为空；已有 `joint_*` 列保持旧算法含义，新规则的最终推荐看 `candidate_recommended`。详见[候选复核算法](../algorithms/shared-candidate-review.md)。

## 0.49 H1 质量与精修 CSV

原始 `SignalH1` 及其 `ImportedFrf` 曲线 CSV 追加 `quality_algorithm`、`estimated_effective_averages`、`h1_accelerance_variance_si`、`quality_assumptions`、`quality_unavailable_reason`。方差列始终是原加速度/力 H1 的复误差平方幅值，SI 单位 `((m/s²)/N)²`，不跟随显示单位；不是位移/力方差或置信区间。端点/缺口/平均不足等不可估计点留空。

`AdvancedSharedModes` 增加 `RefinementParameters`（原/精修频率 Hz、阻尼比、精修复留数及上下残余项）与 `RefinementComparison`（输入、原重构、精修和残差实/虚部，m/N，逐频点行乘子）。共用精修算法、权重方式、假设确认、迭代/停止状态、相同权重下前后误差、原始尺度逐响应误差、标准差下限与受限点数、质量依据。行乘子平方是最小二乘权重。

原扫描参数/曲线/复分量 CSV 不被精修替换；命名版本支持两种精修导出。A/B 的版本方法区分精修权重，选定候选参数与逐响应误差采用该版本的精修结果。仍须人工指定候选对；原稳定性不自动赋给精修后的极点。CSV 沿用 64 MiB 上限和原子写入，不支持回读，完整恢复使用工程 v26。
