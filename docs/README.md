# 实施文档

0.73.2：[统一精修设置](user-guide/refinement-settings.md)。修复频响项切换与交替精修丢失编辑设置、测点关系修改后参数说明未刷新，工程保持 v38。

历史 0.73.1：两种精修直接显示触界的模态编号、参数和上限／下限。

历史 0.73.0：修复展开闪退，复数与实模态均可设置边界和单独移除。

历史 0.72.0：[实模态搜索范围与连续精修](user-guide/real-modal-search-bounds.md)。用户定义逐阶边界，固定参数，独立停止原因，工程 v37。

历史 0.71.0：[单条频响的参数与导出](user-guide/single-frf-parameters.md)。统一当前结果，带符号等效 m/c/k，中文 CSV，工程 v36。

历史 0.70.0：[耦合动力学操作](user-guide/matrix-dynamics.md)、[矩阵实模态算法与验证](algorithms/matrix-dynamics.md)、[模型包字段](formats/matrix-dynamics-model.md)。完整频响方阵联合求解，输出 m/c/k 与参与矩阵，工程 v35。

0.56.0：[候选跨阶对照与代表选择](user-guide/single-representatives.md)、[120 例不同结构验证](algorithms/single-representatives.md)及[验收](requirements/single-representatives.md)。修复同链重复勾选，默认规则保留，工程仍为 v30。

0.55.0：[扫描诊断与边界续扫](user-guide/single-scan-diagnostics.md)、[算法与两组 45 例对照](algorithms/single-scan-continuation.md)、[独立 A/B 对照窗口](user-guide/single-analysis-versions.md)及[验收](requirements/single-scan-diagnostics.md)。工程仍为 v30，与 0.54 数据兼容。

0.54.0：[单响应命名分析版本与 A/B 对照](user-guide/single-analysis-versions.md)，工程写入 v30；历史输入、已应用规则及精修可独立恢复与导出。

0.53.0：[单响应候选操作](user-guide/single-candidate-review.md)、[算法与 45 例盲选对照](algorithms/single-candidate-review.md)，工程写入 v29。

requirements：需求与验收；architecture：数据与依赖；algorithms：公式与处理约定；formats：文件协议；hardware：设备与接线；user-guide：操作说明。

初始规划在 analysis，随开发确认的规格维护在这里。环境说明见 [development.md](development.md)。

0.52.0：[单条频响精修操作](user-guide/single-response-refinement.md)、[算法与独立验证](algorithms/single-response-refinement.md)，工程写入 v28；旧工程另存升级。

0.51.0：新增[精修复核与候选链操作](user-guide/refinement-review.md)、[独立时域验证及算法边界](algorithms/refinement-review.md)，工程保持 v27。

0.50.0：[候选复核操作](user-guide/shared-candidate-review.md)、[算法与 24 例盲测](algorithms/shared-candidate-review.md)，工程升级为 v27。

0.49.0：[H1 质量与共享极点精修操作](user-guide/shared-modal-refinement.md)、[算法与自动选择基准](algorithms/shared-modal-refinement.md)。

0.37.0 分离[信号测量与频响模态流程](requirements/separated-workflows.md)，普通测量无需激励点，频响先保存再按需拟合。操作见[频响与相干](user-guide/continuous-h1.md)。

0.36.1 补齐[测量项删除](requirements/measurement-deletion.md)，操作见[多测点工程](user-guide/multi-point-projects.md)。

0.36.0 见[统一采集与波形概览验收](requirements/unified-workbench.md)、[连续信号使用说明](user-guide/continuous-signals.md)及[免安装包使用](user-guide/portable-package.md)。以下版本条目为阶段记录，已移除的模拟采集与独立硬件电压采集不再作为现行操作入口。

0.34.0 见[敲击分段与复核](user-guide/recorded-impacts.md)、[验收](requirements/recorded-impacts.md)。0.33.0 见[连续记录多响应 H1](user-guide/continuous-h1.md)、[验收](requirements/continuous-h1.md)。0.32.0 见[通道总览与传感器档案](user-guide/sensor-catalog.md)、[本轮验收](requirements/sensor-catalog.md)。0.31.0 见[统一工程与信号归档验收](requirements/project-signals.md)、[工程保存说明](user-guide/projects.md)、[可变通道与设备能力验收](requirements/signal-multichannel.md)、[连续信号使用说明](user-guide/continuous-signals.md)和[工程采集统一规划](architecture/project-acquisition-evolution.md)。

0.27.0 见[信号工作台界面优化](requirements/signal-ui.md)。0.26.0 的交付见[耐久与免安装验收](requirements/reliability-package.md)、[免安装包使用](user-guide/portable-package.md)和[发布工具](../tools/packaging/README.md)。0.25.0 的频段功能见[频段定量分析验收](requirements/signal-bands.md)、[频段计算口径](algorithms/signal-band-power.md)与[连续信号使用说明](user-guide/continuous-signals.md)。完整历史见[阶段验收索引](requirements/README.md)。
