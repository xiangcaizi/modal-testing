# 动力学模型包 v1

> 0.71 起常规界面使用[单条频响当前结果与等效参数](../user-guide/single-frf-parameters.md)。下文保留旧归一化/采用 API 与模型包格式说明；新 CSV 与当前选择不再使用这些旧 UI 规则。

本页说明单条 FRF 的模型包。0.70.0 新增的完整方阵模型采用独立 schema，见[耦合动力学模型包](matrix-dynamics-model.md)；当前应用工程为 v35，以下 v34 为单响应实模态引入时的格式。

0.67.0 新增独立导出，0.68.0 新增实模态元数据，0.69.0 新增中文伴随表。工程仍为 v34，信号记录格式不变。ZIP 包含八个文件，原六个英文文件保留接口，增加“模态参数.csv”“频响曲线.csv”。CSV 使用 UTF-8 BOM，数值为不随区域变化的十进制；缺失值为空，JSON 缺失物理参数为 null。

独立动力学 CSV 的语言由 `ResultExportRequest.TableLanguage` 指定（English=0，Chinese=1），API 缺省英文兼容既有调用，桌面常用导出缺省中文。中文仅替换列名和已定义枚举标签，数值/单位/外部测点名称/备注不变，不把阻尼比和误差比例隐式乘 100。跨点实模态 m/c/k 明确标为“归一化”，同点标为“测点等效”；缺失值由相邻中文状态解释。ZIP 始终包含两种语言，脚本只读英文字段，schema 保持 `modal-dynamics-v1`。

## 复数模型

采用 `s = +j 2πf`：

`H(s) = Σ [R/(s-p) + conj(R)/(s-conj(p))] + U + L/s²`。

`p = -ζ ωn + j ωn sqrt(1-ζ²)`，`ωn = 2π fn`。H 为位移/力 m/N；p 为 1/s，R 为 m/(N·s)，U 为 m/N，L 为 m/(N·s²)。U、L 属于整个模型，不按模态重复相加。加速度/力为 `s² H(s)`。

`model.json` 的 `schema=modal-dynamics-v1`，包含：

- `result_origin`：`original-identification`、`refinement` 或 `real-modal`，严格取显式选择，不依赖采用开关。
- `algorithm`、`identification_algorithm`：所选模型算法与初始识别算法。
- `input_fingerprint`、`input_source`、`measurement_id/name`、`response/excitation`（编号、方向、可选坐标 m）。
- `minimum_hz/maximum_hz`、`upper_residual_m_per_n`、`lower_residual_m_per_n_s2`。
- `modes`：编号、频率、阻尼比、极点实虚部、留数实虚部，以及可空的等效 m/k/c 与适用状态。
- `relative_complex_error`：所选结果的复数相对误差。
- `adopted` 表示所选复数结果是否当前采用；`adoption_eligible` 仅为精修采用门槛，原结果为 null。实模态为独立结果，不适用复数采用开关，对应 false/null。
- `review_status`：原结果为 `not-evaluated`；复数精修为 `eligible-for-adoption` 或 `needs-review`；实模态为 `same-data-fit-satisfied` 或 `needs-review`。这不是独立验证结论。
- `review_reason/review_details/refinement_stop`：保存复核依据和停止原因，不因允许输出而覆盖失败状态。

原识别/复数精修的 `parameters.csv` 输出 fn、ζ、极点、复数留数、模型 U/L、可空 m/k/c、测点/方向、来源与复核状态、实际频段及误差/原因。实模态 CSV 见下节。`frf.csv` 在已保存的完整拟合频段网格输出实测与所选模型的实虚部、幅值和相位（deg），以及实测减模型的残差；零幅值的相位留空。

## 实模态 m/c/k 与参与系数

`result_origin=real-modal` 时 `real_modal` 为对象，其余来源为 null。含 `basis`、`interpretation`、`equation`、`force_polarity`、`seed_source`、`iterations`、`parameters[]`；逐模态字段为 `number/frequency_hz/damping_ratio/static_compliance_m_per_n/mass_kg/damping_n_s_per_m/stiffness_n_per_m/input_gain/response_gain`。

`basis=TransferUnitMass` 表示跨点传递频响的 m=1 kg 归一化；`DrivingPoint` 表示用户声明同点同向的测点等效参数。计算 `H=sum(input_gain*response_gain/(m*s^2+c*s+k))+U+L/s^2`。包顶层 U/L 已包含参考力符号，不得再次乘符号或按模态累加。静态柔度 B 为符号修正后的系数；输出曲线保持原始记录约定。

实模态 `parameters.csv` 使用 `mass_kg/damping_n_s_per_m/stiffness_n_per_m/input_gain/response_gain/normalization`，保留频率、阻尼比、B、模型残余项、测量 ID/名称、测点方向、频段、误差与复核说明。读取器应按列名和 result_origin 识别，不能按列序号兼容旧表。m/c/k 不能脱离 normalization 和参与系数单独解释。

同点模型 B=0 时，m/c/k 为 null（CSV 空），该项贡献为零、需复核。传统 `modes` 同时保留完全等价的共轭极点/留数；跨点时其 `effective_*` 仍为 null，状态为 `unit-mass-normalization-see-real-modal-parameters`，同点状态为 `declared-driving-point`。Python/MATLAB 示例核对两种重构一致。

## 原识别／复数精修的直接换算条件

在同点、同有符号方向的 FRF 中，经典实模态的留数应为纯虚数。实现仅容许浮点舍入量 `|Re(R)| <= 1e-8 |Im(R)|`，不会对一般复数模态作近似投影。

令 `ωd = ωn sqrt(1-ζ²)`，`α = -2ωd Im(R)`。仅 α>0 时，`m_eff=1/α`，`k_eff=m_eff ωn²`，`c_eff=2ζωn m_eff`。换算值还须有限且为正。

`physical_parameter_status` 为 available / point-or-direction-not-driving-point / complex-mode / nonpositive-modal-coefficient / outside-numerical-range。缺失、跨点、不同有符号方向或已知坐标冲突都不换算。此状态说明代数适用性，与精修是否通过采用门槛是两回事。

一般复留数 R=a+jb 对应二阶项 `[2a s + 2(ζωn a - ωd b)]/[s²+2ζωn s+ωn²]`；存在分子一次项时，不能直接视作恒定模态力增益的实振子。残余项仅在拟合频段解释，不据此声称获得全频时域结构模型。

## 参考与验证范围

铣削程序可能直接使用刀尖复数 FRF，或使用固有频率、阻尼比、模态刚度组成的模态模型：[Schmitz 2024](https://www.mdpi.com/2504-4494/8/3/109)，[Altintas 等 2008](https://www.mm.bme.hu/~dombovari/Downloads/2008_CIRPJMST_AltintasStepanMerdolDombo.pdf)。本包不提供切削力系数、整机物理 M/C/K 矩阵或未测的频响分量。

自动验证覆盖解析振子的 m/k/c 恢复与独立频响重构、跨点/未知方向/复留数/非正系数拒绝换算、未通过精修的显式输出、原结果/精修切换、项目状态不变、ZIP 原子写入和取消。WPF 离屏验证覆盖紧凑布局和无硬件调用；Python 示例核对真实导出网格。MATLAB 示例是否实际运行须以当次验证记录为准。
