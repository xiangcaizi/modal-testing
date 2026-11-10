# 连续记录敲击识别与复核

0.34.0，2026-11-10。

交付范围：

- 一个力参考、多个加速度响应的连续记录；分块识别候选，质量筛查和逐次复核，不限制为两路。
- 明确接受、排除、待复核三种状态及原因；批量接受保留人工排除；设置/决定变化使下游结果失效。
- 多响应时域复核、统一接受集合的 H1/相干、模态拟合、工程保存/另存/重开与 CSV/PDF 来源说明。
- 工程格式 v16，读取 v1—v15，旧工程另存保护；原始记录格式与数据不变。
- 自动化验证实际 WPF 宽窄界面、数值真值、异常输入、取消及发布包，硬件未参与。

使用说明见[敲击复核](../user-guide/recorded-impacts.md)，筛查限制与公式见[算法](../algorithms/recorded-impacts.md)。待完成真实硬件标定、噪声和敲击重复性验收。软件侧后续优先长记录性能与更大候选集合体验；更先进的窗函数与模态识别需单独验证。

验证结果：Release 全量 932 项通过（Core 175、Storage 385、Numerics 127、Integration 179、Acquisition 66），常规 Debug/F5 构建 0 警告、0 错误。记录在 `artifacts/test-results/recorded-impacts-release-final/`。

最终离屏证据 `artifacts/validation/signal-impacts/20261110-005403/`：9 张宽窄窗口截图、4 页 PDF、绑定错误 0，恢复解析频率 120.000000006 Hz，4 个候选中接受 2 次；人工排除保留，另存/重开、原始文件 SHA-256 不变及实际 v15 工程读取通过。既有 Welch/共同模态界面复验见 `artifacts/validation/signal-transfer/20261110-005439/`。

免安装包检查流程同时覆盖连续 Welch 与敲击识别、接受、H1、工程重开，断言硬件调用为 0。正式产物与源码节点以 `artifacts/packages/ModalTesting-0.34.0-win-x64.validation.json` 为准。
