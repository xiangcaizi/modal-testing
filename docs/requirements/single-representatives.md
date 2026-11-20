# 代表选择与跨阶对照验收（0.56.0）

范围：修复完整候选链重复自动勾选，提供主动使用的链内一致性代表，增加候选列表/局部曲线/跨阶变化联动窗口，扩充不同结构基准与一对一真值评价。默认质量规则与门槛不变，工程保持 v30。报告扩展和新的高噪声极点求解器不在本轮范围。

验证结果：

- 1268 项全量回归通过：Core 202、Storage 393、Acquisition 89、Numerics 249、Integration 335。TRX 位于 `artifacts/test-results/20261120-representatives-full/`；新增 4 项数值/评价测试及 3 项工作流测试。
- 回归复现一条链中早期稳定、阻尼跳变、后期重新稳定的情形，自动勾选仅保留一个代表且可重构。链内一致性选择只用合格候选、有局部误差约束、不改变旧扫描与已提交结果。
- 一对一评价覆盖近频争用时的最大匹配、重复候选和多余极点；共同/新增/丢失模态分开统计，不能用新增模态误差推断原有模态变差。
- 替代策略与单链替换保留其他链、原重构、历史版本，参数/质量规则草稿阻止应用。重构并保存重开后实际候选键保持，格式仍为 v30。
- 120 例报告：`artifacts/validation/single-representatives/20261120-090355/report.json`，旁边 `summary.json` 为可复现汇总。72 例开发结构与 48 例保留结构同时覆盖频域/独立周期时域 H1；没有根据保留组结果修改策略。全部改善、退步、遗漏及误选见[算法说明](../algorithms/single-representatives.md)。
- 原 90 例重跑并补齐共同模态评价：`artifacts/validation/single-candidates/20261120-091252/report.json` 与 `artifacts/validation/single-candidates/20261120-091359-holdout/report.json`。
- 真实离屏 WPF 三尺寸 1200×820 / 900×680 / 760×600：`artifacts/validation/single-chain-ui/20261120-091509/report.json`，8 张截图，硬件访问 0、绑定错误 0；检查局部图、跨阶图、完整理由、策略页、焦点同步、单链替换、已提交结果保持与重构后保存重开。缩小窗口时选中行保持可见。
- 原候选页回归：`artifacts/validation/single-candidates-ui/20261120-091511/report.json`。发布前自检：`artifacts/validation/single-representatives-package-preflight/package-check.json`。发布包压缩前/解压后另检查 `SingleRepresentativesVerified`，最终交付报告位于 `artifacts/packages/ModalTesting-0.56.0-win-x64.validation.json`。

本轮对照不证明通用精度提升：部分案例参数与独立重构误差变差，漏选和误选仍存在；噪声假设、相干干扰与硬件精度限制保持。操作见[跨阶对照与代表选择](../user-guide/single-representatives.md)。
