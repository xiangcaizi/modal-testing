# 算法规格

维护预处理、窗、谱平均、FRF、相干、拟合、残余项和归一化的明确定义。每项定义同时记录输入单位、适用条件和验证数据。

后续完成[分母迭代扫描的 302 例研究](iterated-lscf-study.md)：条件噪声规则获得近频收益，默认严格规则和新弱模态仍未达目标，未通过[冻结的接入条件](iterated-lscf-study-protocol.md)。生产算法保持；报告保留三方法对照、跨阶阶段、数值追踪与反例。

2026-11-20 完成[单响应扫描加权研究](weighted-lscf-study.md)：238 例对照未通过[预先固定的接入条件](weighted-lscf-study-protocol.md)，保留 0.57.0 生产算法。汇总包含漏选/误选、共同模态偏差、独立记录、相同覆盖子集及退步案例。

当前已实现[孤立模态局部拟合](isolated-mode-fitting.md)，包括复数模型、求解方式、误差定义、质量提示和适用边界。

初始研究见 analysis/模态测试复刻分析.md；其余建议方法尚未实现或验证。

0.7.0 增加[敲击平均谱、H1 与相干](impact-spectra.md)，包含窗、单边谱归一化、相干空值及输入失效规则。

0.9.0 增加[敲击 H1 转换与局部模态拟合](spectral-modal-fitting.md)，定义有效频段、复数物理量转换、来源校验和失效规则。

0.10.0 增加[2—4 阶联合模态拟合](joint-modal-fitting.md)，定义人工初值、搜索范围、线性 QR/非线性搜索、重叠与弱模态检查。

0.11.0 增加[候选初值与固定阶数扰动检查](automatic-modal-analysis.md)，定义突出度筛选、原始尖峰过滤、参数敏感性和同频段误差比较。

0.15.0 增加[多测点共同模态与相对实振型](shared-modal-fitting.md)，定义固定参考、同轴输入、共享参数求解、方向修正和稳定符号约定。

0.45.0 增加[多参考 pLSCF 核心与联合 LSFD](polyreference-identification.md)，配套独立解析基准；0.46.0 接入产品扫描、选择、重构、工程保存和 CSV。现有[单参考 LSCF 与 CMIF](lscf-identification.md)继续保留。
