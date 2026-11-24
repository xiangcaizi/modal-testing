# 动力学模型包 v1

0.67.0 新增独立导出，不改变工程 v33 或信号记录格式。ZIP 固定包含六个文件，UTF-8，数值为不随区域变化的十进制；CSV 缺失值为空，JSON 缺失物理参数为 null。

## 复数模型

采用 `s = +j 2πf`：

`H(s) = Σ [R/(s-p) + conj(R)/(s-conj(p))] + U + L/s²`。

`p = -ζ ωn + j ωn sqrt(1-ζ²)`，`ωn = 2π fn`。H 为位移/力 m/N；p 为 1/s，R 为 m/(N·s)，U 为 m/N，L 为 m/(N·s²)。U、L 属于整个模型，不按模态重复相加。加速度/力为 `s² H(s)`。

`model.json` 的 `schema=modal-dynamics-v1`，包含：

- `result_origin`：`original-identification` 或 `refinement`，严格取显式选择，不依赖采用开关。
- `algorithm`、`identification_algorithm`：所选模型算法与初始识别算法。
- `input_fingerprint`、`input_source`、`measurement_id/name`、`response/excitation`（编号、方向、可选坐标 m）。
- `minimum_hz/maximum_hz`、`upper_residual_m_per_n`、`lower_residual_m_per_n_s2`。
- `modes`：编号、频率、阻尼比、极点实虚部、留数实虚部，以及可空的等效 m/k/c 与适用状态。
- `relative_complex_error`：所选结果的复数相对误差。
- `adopted` 表示所选结果是否当前采用；`adoption_eligible` 仅为精修采用门槛，原结果为 null。
- `review_status`：原结果为 `not-evaluated`；精修为 `eligible-for-adoption` 或 `needs-review`。这不是独立验证结论。
- `review_reason/review_details/refinement_stop`：保存复核依据和停止原因，不因允许输出而覆盖失败状态。

`parameters.csv` 输出 fn、ζ、极点、复数留数、模型 U/L、可空 m/k/c、测点/方向、来源与复核状态、实际频段及误差/原因。`frf.csv` 在已保存的完整拟合频段网格输出实测与所选模型的实虚部、幅值和相位（deg），以及实测减模型的残差；零幅值的相位留空。

## 等效实模态参数的适用条件

在同点、同有符号方向的 FRF 中，经典实模态的留数应为纯虚数。实现仅容许浮点舍入量 `|Re(R)| <= 1e-8 |Im(R)|`，不会对一般复数模态作近似投影。

令 `ωd = ωn sqrt(1-ζ²)`，`α = -2ωd Im(R)`。仅 α>0 时，`m_eff=1/α`，`k_eff=m_eff ωn²`，`c_eff=2ζωn m_eff`。换算值还须有限且为正。

`physical_parameter_status` 为 available / point-or-direction-not-driving-point / complex-mode / nonpositive-modal-coefficient / outside-numerical-range。缺失、跨点、不同有符号方向或已知坐标冲突都不换算。此状态说明代数适用性，与精修是否通过采用门槛是两回事。

一般复留数 R=a+jb 对应二阶项 `[2a s + 2(ζωn a - ωd b)]/[s²+2ζωn s+ωn²]`；存在分子一次项时，不能直接视作恒定模态力增益的实振子。残余项仅在拟合频段解释，不据此声称获得全频时域结构模型。

## 参考与验证范围

铣削程序可能直接使用刀尖复数 FRF，或使用固有频率、阻尼比、模态刚度组成的模态模型：[Schmitz 2024](https://www.mdpi.com/2504-4494/8/3/109)，[Altintas 等 2008](https://www.mm.bme.hu/~dombovari/Downloads/2008_CIRPJMST_AltintasStepanMerdolDombo.pdf)。本包不提供切削力系数、整机物理 M/C/K 矩阵或未测的频响分量。

自动验证覆盖解析振子的 m/k/c 恢复与独立频响重构、跨点/未知方向/复留数/非正系数拒绝换算、未通过精修的显式输出、原结果/精修切换、项目状态不变、ZIP 原子写入和取消。WPF 离屏验证覆盖紧凑布局和无硬件调用；Python 示例核对真实导出网格。MATLAB 示例是否实际运行须以当次验证记录为准。
