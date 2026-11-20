# 保存对象、扫描诊断与对照窗口验收（0.55.0）

范围：修复局部拟合页面误保留隐藏高级结果；新增单响应扫描阶段诊断及边界条件续扫；将分析版本改为独立窗口，明确 A/B 历史来源、原始/精修状态，按链汇总候选并提供完整理由与独立放大图。继续使用现有 LSCF/LSFD，工程保持 v30。

已验证：

- 全量 1261 项通过：Core 202、Storage 393、Acquisition 89、Numerics 245、Integration 332。结果：`artifacts/test-results/20261120-single-diagnostics-full/`。新增 4 项数值与 4 项工作流测试。
- 保存按钮及直接保存接口同时校验当前方法；显示、保存使用已计算频段和阶次，不混入参数草稿。历史查看、CSV 导出仍可用。
- 续扫增加 2 阶而不放宽规则；验证旧极点、逐阶估计、手工勾选、已提交重构及精修保持，历史版本不变，取消不发布结果。待扫描/规则草稿、来源不符及复算前缀不一致拒绝。
- 续扫后的 22 阶结果保存重开一致；0.54 的 v30 打开不要求另存升级。不同阶次扫描不自动对照候选键，仍可进行曲线与人工参数对照。
- 真实离屏 WPF 对照窗口 1200×820 / 900×680 / 760×600，检查 A/B 固定选择、参数、完整曲线、残差、按链/全部阶次、独立放大快照、保存对象限制、重开/载入副本和 CSV。`artifacts/validation/single-versions-ui/20261120-081827/report.json`：硬件访问 0、绑定错误 0、表格横向滚动宽度 0。
- 主候选页诊断及详细理由宽窄尺寸、原有筛选和候选操作：`artifacts/validation/single-candidates-ui/20261120-082536/report.json`。共同模态新版窗口回归：`artifacts/validation/polyreference-ui/20261120-081842/report.json`。均无硬件访问和绑定错误。
- 第一组 45 例正式算法报告：`artifacts/validation/single-candidates/20261120-082550/report.json`；额外组：`artifacts/validation/single-candidates/20261120-082630-holdout/report.json`。分别 6 例、4 例减少漏选，本批次无新增误选；选中参数偏差仍可能增大。完整统计见[算法与边界](../algorithms/single-scan-continuation.md)。
- 发布前自检：`artifacts/validation/single-diagnostics-package-preflight/package-check.json`。免安装自检加入 `SingleSaveTargetGuarded` 和 `SingleScanDiagnosticsRestored` 检查；发布脚本另在压缩前及解压后执行相同检查，最终报告与 ZIP 一起保存在 `artifacts/packages/ModalTesting-0.55.0-win-x64.validation.json`。

操作见[扫描诊断](../user-guide/single-scan-diagnostics.md)与[分析版本](../user-guide/single-analysis-versions.md)。离线回归不等同于实机精度验收；本轮未处理通用高噪声极点生成、相干干扰识别、多参考精修或统计置信区间。
