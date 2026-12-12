# 用户说明

当前公开软件为 **0.79.0**，峰值和削顶定位会自动滚动到目标图表，削顶定位同时恢复自动纵轴。见[更新说明](../releases/0.79.0.md)。**0.79.0 图解手册与练习**已按实际页面重新制作，新增峰值与削顶定位、通道纠错及档案目标通道步骤；详细说明见[信号后处理说明](continuous-signals.md)、[档案操作说明](sensor-catalog.md)和软件包内 `docs`。

新增[初次识别范围](initial-identification.md)，支持局部逐阶参数和扫描候选阻尼范围。软件已统一[选择模态](modal-selection.md)、精修查看、逐阶范围错误提示、复制及导出操作；单条与共同方法均恢复保存时的查看位置，单条各方法的会话设置独立保留。图解资料包含 60 页分步说明、56 张实际页面框选截图及练习。工程格式升级为 v43，旧工程读取后另存新版。四组主要练习和六份工程已重新计算并验证，另附削顶定位练习；本地资料位于 `artifacts/user-manual/0.79.0-release/`。

- [下载图解手册与练习包](https://github.com/xiangcaizi/modal-testing/releases/download/v0.79.0/ModalTesting-0.79.0-UserGuide-and-Examples.zip)：完整解压，打开 `开始阅读.html`；同目录提供 PDF。
- [下载 0.79.0 软件](https://github.com/xiangcaizi/modal-testing/releases/tag/v0.79.0)：选择 Windows x64 软件包。
- [下载与分享说明](github-sharing.md)：公开仓库可直接分享链接。

先练习“双频信号后处理”，再练习“三次敲击 → H1 → 单条模态”，再练习“单参考三响应共同实模态”，最后完成“X/Y 双参考矩阵”。这些文件明确标为非实测，不需要采集卡。包内有保存与重开、中文导出、传感器配置、连续采集与实时敲击的操作步骤。工程和同名 `.data` 文件夹应一起保存、移动。

本地生成的大文件位于不提交到 Git 的 `artifacts` 目录，发行附件单独上传到 Releases；重新生成与验证方式见[手册生成说明](../../tools/manual/README.md)。单参考精修入口见[共同实模态精修](shared-real-refinement.md)。振型的查看、复制和输出见[振型输出说明](mode-shape-output.md)。当前参数语义另见[单条频响参数](single-frf-parameters.md)和[共同模态当前结果](common-modal-current.md)。

## 历史版本说明

以下保留开发历程，部分入口、参数解释和导出形式已被后续版本替换。初次操作请优先使用上面的 0.79.0 图解手册。

0.69.0：[动力学导出](dynamics-export.md)默认中文表格，区分复数精修与实模态结果，解释质量空值并直接进入动力学参数；模型包保留英文程序接口，工程仍为 v34。

0.68.0：[实模态动力学参数](real-modal-dynamics.md)可拟合并输出质量、阻尼和刚度；跨点数据明确采用单位质量归一化并附参与系数。工程为 v34。

0.67.0：[动力学模型导出](dynamics-export.md)明确选择原识别/本次精修，支持未通过复核的结果输出及 MATLAB / Python 模型包。工程为 v33。

当前版本 0.63.0：新增[实时敲击测试](live-impacts.md)，在采集过程中逐次检查，累计合格次数后自动显示频响与相干。工程为 v32，旧工程另存升级；[IEPE 线路检查](iepe-diagnostics.md)、[疑似重复候选复核](single-duplicate-review.md)与[精修的明确采用](single-response-refinement.md)继续适用。

0.57：[输入诊断与修正](modal-input-diagnosis.md)连接单响应高级识别的频段/分辨率提示、原始记录重算和修正前后输入对照。

“频响与模态”流程保留[频响项删除](multi-point-projects.md)：顶部选择频响项后点击“删除当前项”，确认后保存工程。

默认“信号测量”无需激励点，完成后处理即可保存；需要时切换“频响与模态”，先计算频响与相干，再按需拟合。新录制统一使用[信号采集](continuous-signals.md)，在“通道与传感器”中设置物理输入、AC/DC、IEPE 和标定；随后可进行[敲击复核](recorded-impacts.md)、[多响应 H1](continuous-h1.md)及模态分析。软件打开方式见[免安装包使用](portable-package.md)。

当前操作另见[统一模态分析](unified-modal-analysis.md)、[共同模态](shared-modal-fitting.md)和[结果导出](result-export.md)。原始 H1、拟合输入的位移/力频响分别导出，CSV 保留可用相干。

以下版本条目是历史说明；模拟采集和旧硬件电压采集入口已移除，已有记录仍可读取。

当前可使用 [FRF 导入与曲线查看](frf-import.md)、[CMP 模态参数导入](cmp-import.md)、[基础孤立模态拟合](modal-fitting.md)、[多模态自动分析辅助](automatic-modal-analysis.md)和[工程保存重开](projects.md)。开发环境与启动方式见 [开发说明](../development.md)。硬件与传感器兼容性仍需实机验证；CMP 导出尚未实现。

0.6.0 新增[模拟敲击、复核与原始记录回放](simulated-acquisition.md)，所有操作均可在无硬件时验证。

0.7.0 新增[从敲击记录计算频响与相干](impact-spectra.md)，结果和处理选项随工程保存。

0.8.0 新增[USB-4431 原始电压接入页](hardware-voltage.md)。设备缺席时可检查未连接状态并继续模拟流程；真实输入采集尚待实机验收。

0.9.0 新增[模拟敲击到局部模态拟合完整流程](spectral-modal-fitting.md)，含曲线、残差、质量提示和保存重开。

0.10.0 新增[多模态联合拟合](joint-modal-fitting.md)，可用独立双模态、相邻峰、噪声和四阶样例验证。

0.11.0 新增[自动分析辅助](automatic-modal-analysis.md)，无需提供准确初值即可完成可分辨峰拟合及四次扰动检查，支持双模态模拟和可重复开发侧验证工具。

0.12.0 新增[FRF/CSV 结果导出](result-export.md)，可输出原始或拟合曲线、H1/相干、参数、残差比较与稳定性检查摘要。

0.13.0 将单/多模态及两种输入整合到[统一模态分析](unified-modal-analysis.md)，旧版使用说明仅保留作阶段记录。

0.14.0 新增[多测点工程](multi-point-projects.md)，按测量项保存输入和拟合结果，CSV 保留测点关联。

0.15.0 新增[共同模态](shared-modal-fitting.md)，同时拟合多个测点，查看同轴相对实振型、逐点重构并导出 CSV。

0.16.0 新增[结构与振型动画](structure-animation.md)，显式连接测量节点，支持 XY/XZ/YZ 与等轴测视图、相位/幅度/播放速度控制，连接关系随工程保存。

0.17.0 新增[分析报告与图表](analysis-report.md)：结果快照预览、PDF、PNG 和附来源清单的图表包。
