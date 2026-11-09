# 自动验证

0.26.0 的 Debug 与 Release 全量各 **812 项通过**：Core 152、Storage 331、Numerics 115、Acquisition 62、Integration 152。新增发布自检的隔离录制、频段真值、集合重开、CSV/PNG/PDF 依赖，以及已有/相对输出目录拒绝用例；全部旧功能继续回归。证据位于 `artifacts/test-results/reliability-debug/` 与 `reliability-release/`。另有实际 exe 解压启动验证、六项发布保护检查及独立的实时耐久验证，不计入 xUnit 用例数。

0.25.0 阶段五项目最终合计 810 项通过：Core 152、Storage 331、Numerics 115、Acquisition 62、Integration 150。先全量运行 809 项，再新增图表快照用例并复跑全部 Integration；最终图表背景与错误提示调整另复跑频段流程用例和实际 WPF 流程。新增频段积分真值、DC/Nyquist、单位平方缩放、零分母、窄频段、缓存、参考失效、全选项同步失败不提交、集合/工作区版本兼容、独立 CSV 解析和可见控件绑定验证，见[频段验收记录](../docs/requirements/signal-bands.md)。0.24.0 的 774 项见[区段验收记录](../docs/requirements/signal-regions.md)；0.23.0 的 743 项见[采集验收记录](../docs/requirements/signal-capture-health.md)。下方旧阶段计数保留为历史记录。

已建立五个 xUnit 测试项目：Core（单位、数据约束和工程关联）、Storage（FRF/CMP 解析、工程往返、版本兼容和写入保护）、Numerics（独立合成真值、频率/阻尼与质量提示）、Acquisition（模拟、触发、连续性、取消、回放及 NI 任务生命周期替身测试）、Integration（导入/拟合/采集/工程流程、图表、窗口加载与表格绑定）。0.14.0 共 497 项：Core 79、Storage 229、Numerics 57、Acquisition 47、Integration 85。新增 FRF/CSV 导出、单位/物理量/空值/来源约束、覆盖/取消/占用保护、独立 CSV 解析及导出窗口绑定；既有测试继续保留。新增统一入口的来源/方法切换、草稿、取消、保存重开、导出及实际控件绑定检查。运行 `dotnet test ModalTesting.sln --artifacts-path artifacts/isolated-build` 或 VS Code“项目: 测试”。

Integration 为 Windows 下的 ViewModel 和 WPF 控件验证，不操作真实设备或原生文件对话框。开发侧界面检查见[敲击拟合验收](../docs/requirements/spectral-modal-fitting.md)和[电压接入验收](../docs/requirements/hardware-voltage.md)。Acquisition 测试不需要硬件或 WPF，注入的 NI 替身不会加载厂商 DLL。Shared/AnalyticSpectrum.cs 为链接到三个测试项目的独立解析谱样例；其中原始冲激只用于合法的来源关联，不宣称解析谱由该冲激 FFT 得到。

固定样本位于 data/fixtures。合成真值、外部参考和真实测量分别标记来源；硬件测试须显式启动。

0.14.0 多测点集合、五点合成输入、符号/方向/点序/结果归属、全部旧版本迁移与实际选择器绑定证据见[多测点验收](../docs/requirements/multi-point-projects.md)。
