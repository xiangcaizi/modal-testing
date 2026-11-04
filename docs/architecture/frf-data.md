# FRF 数据与导入流程

## 模块边界

- Core：`FrfSample`、`FrequencyResponse`、`FrfUnit`、`FrfQuantity`、`UnitOrigin`。独立于 WPF、文件 IO 和供应商 SDK。
- Storage：`FrfReader` 和 `FrfImport`。解析后先返回经过校验的原始点及可缺失的单位；`ResolveUnit` 生成 SI 数据模型。
- Desktop：`MainWindow` 处理文件和单位对话框，`MainWindowViewModel` 管理导入状态、当前数据和图表。`FrfAnalysisView` 展示曲线及表格。
- Numerics 和 Acquisition：保留后续算法和设备边界，本阶段未增加其业务实现。

## 数据字典

| 属性 | 定义 |
| --- | --- |
| FrequencyHz | 非负且严格递增的频率；允许非等间隔 |
| OriginalSamples | 原始复数数值，只读副本 |
| Samples | 统一 SI 后的复数数值，只读副本 |
| SourceUnit | 原始符号、物理量、SI 符号、换算乘数 |
| UnitOrigin | FileHeader 或 UserSelection；无隐式推断 |
| Source | 来源文件完整路径；用于追溯，不等同于工程标识 |
| Magnitude / PhaseDegrees | 从复数计算的只读量；零幅值的相位为 NaN |

尚未定义测点编号、激励/响应方向、采集配置、工程标识或保存格式；当前文件不能可靠提供这些信息。后续应使用独立测量元数据关联，不通过文件名自动假定。

## 状态与一致性

导入顺序为：选择文件 → 后台读取与完整校验 → 必要时明确单位 → SI 换算 → 替换当前数据及图表。前四步失败或取消时，旧数据、图表及来源保留。读取期间禁用重复导入，关闭窗口会请求取消读取。

显示频段、鼠标缩放和曲线种类是视图状态。应用频段会重新计算该频段内的图表范围；数据表与原始数组保持完整。当前没有模态结果，不存在拟合结果失效传播；加入拟合后需要另行建立依赖规则。

对磁盘导入使用只读文件流，读取时禁止其他写入共享。解析支持取消，文件大小、行长度及点数设有上限。GUI 委托恢复到 UI 线程后询问单位；后台不创建 WPF 控件。
