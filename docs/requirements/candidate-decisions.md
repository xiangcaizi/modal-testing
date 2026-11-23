# 候选判断与操作入口验收（0.59）

2026-11-23。目标是让用户区分已采用判据的判断、待重构勾选与已提交结果，并从主要未通过原因进入既有处理流程。

## 范围与实现边界

- 单响应候选卡片从已保存评估读取当前判据，不使用尚未重新评估的确认框草稿。
- 主要原因按本阶和相邻前阶的结构化数值提取，不截取说明字符串猜测状态。未采用判据的信息不作为当前拒绝原因；完整提示仍保留。
- 优先显示阶次重构失败、覆盖、分辨率、幅值、已采用判据的质量问题，再显示匹配/连续比较不足。一次显示优先检查项，不宣称只有这一个问题。
- 上一阶问题定位到上一阶候选；已有输入诊断增加可定位的频段、分辨率、H1 与记录质量区域。导航只改变查看焦点，修正仍经已有显式操作。
- 已通过候选仍需人工勾选与成功重构。旧扫描引导主动评估；忙碌期间入口不可用，旧扫描遇未应用参数草稿时不触发评估。
- 单响应、共享极点、版本对比、完整原因和只读对照统一判据名称。两种规则不是可靠性等级。
- 对照保留相邻阶次和完整数值；紧凑表格显示状态与整段误差，噪声比在选中行的详情中显示。当前判据和比较判据明确区分。

只修改核心模型的中文原因名称；推荐判定、计算公式、阈值、默认选取、扫描、精修、导出字段标识和工程 v30 均未更改。本版未开展新算法或统计置信区间研究。

## 自动化结果

最终回归合计 **1,309 项通过**：Core 208、Storage 393、Numerics 272、Acquisition 89、Integration 347。首次全套运行中，版本摘要遗漏“已确认条件”提示导致 1 项失败，补回提示后重跑全部 Integration 347 项通过；其余四个测试项目均已通过。随后仅调整计数说明和“尚无已提交结果”的显示分支，并通过最终实际 WPF 验证。

新增 7 个针对性测试用例：未采用噪声判据时不能把噪声不足当拒绝原因；采用噪声判据时整段误差仅作提示；前阶覆盖/分辨率问题定位；缺少 H1、重构失败与旧扫描。既有流程测试增加草稿不冒充已应用判据、勾选和已提交状态分离的断言。

- 初轮 TRX：`artifacts/test-results/20261123-candidate-guidance/`。
- 修复后的 Integration TRX：`artifacts/test-results/20261123-candidate-guidance-final/`。
- 实际 WPF 候选页和对照：`artifacts/validation/single-candidates-ui/20261123-015815/`。主窗口 1200×820、900×680、760×600；对照 1100×800、900×680、760×600。校验小窗口按钮可滚动到达、选择与重构分离、比较只读、筛选、草稿、取消、旧扫描和保存重开。
- 输入诊断：`artifacts/validation/modal-input-ui/20261123-015815/`。含 700×600 小窗口；三种区域定位和实际按钮打开对应候选/区域成功，查看保留扫描与勾选，修正的原版本保护及重开通过。
- 跨阶与共享候选：`artifacts/validation/single-chain-ui/20261123-015815/`、`artifacts/validation/shared-candidate-review-ui/20261123-015815/`。

上述界面检查无绑定错误，硬件调用为 0；没有操作 NI 或用户工程。截图为隔离测试数据，未增加产品仿真入口。最小窗口内容允许纵向滚动，左侧设置可主动收起。

## 复现

```powershell
dotnet build tools/validation/OfflineValidation/OfflineValidation.csproj --configuration Release --artifacts-path artifacts/isolated-build
dotnet artifacts/isolated-build/bin/OfflineValidation/release/OfflineValidation.dll --single-candidates-ui
dotnet artifacts/isolated-build/bin/OfflineValidation/release/OfflineValidation.dll --modal-input-ui
dotnet artifacts/isolated-build/bin/OfflineValidation/release/OfflineValidation.dll --single-chain-ui
dotnet artifacts/isolated-build/bin/OfflineValidation/release/OfflineValidation.dll --shared-candidate-review-ui
```

输出使用新的运行时间目录。既有算法审计及已冻结研究材料保留，未用本轮界面测试宣称识别准确度升级。
