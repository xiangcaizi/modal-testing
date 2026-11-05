# 多测点工程阶段验收（0.14.0）

日期：2026-11-05。范围为测量集合、逐项采集/分析、关联导出和工程迁移；没有新增共同极点或振型算法。

## 已交付

- 1—128 个测量项，稳定 GUID、唯一名称、响应点/激励点、正负 XYZ 方向与可空米制坐标。
- 各项独立保存 FRF、敲击会话、谱处理选项、平均谱、两种单模态结果及一份联合结果；实际窗口顶部选择器与既有分析页连通。
- 已有 FRF 时成功导入新增测量项；失败、取消、未选择单位不会新增。忙碌期间禁止切换或新增。
- 会话中的测点、采集及分析编辑草稿分别保留；工程仅保存已应用数据。输入失效和清除结果只作用于当前项。
- 工程格式 8，兼容读取 1—7，旧数据迁移到一个几何未设置的测量项；所有项都通过关联校验后才替换当前工程。
- CSV schema v2 增加测量项 ID、名称及两端点号、方向、坐标；曲线符号不因标签改变。FRF 文件格式不变。
- CMP 和未标定硬件电压仍是工程公共内容，界面明确提示没有测点关联。

## 自动检查与证据

最终 Debug/Release 各 **497/497** 通过：Core 79、Storage 229、Numerics 57、Acquisition 47、Integration 85。TRX 位于 `artifacts/test-results/measurements/verified-debug_*.trx`、`verified-release_*.trx`；独立汇总为同目录 `summary.json`。

新增覆盖：不可变集合和唯一身份、坐标与方向约束、v8 非选中项损坏/输入指纹/孤立结果拒绝、1—7 各旧版迁移、五点导入与拟合、删除外部源文件后的保存重开、乱序选择、方向和系数符号、CSV 身份、逐项采集/谱失效、草稿隔离、忙碌保护以及真实 WPF 选择器新增/重命名/切换绑定。

首轮 Release 中发现旧统一入口测试在导入完成回调里立刻模拟选择，可能早于导入排队的绑定刷新。测试改为等待 WPF ApplicationIdle 再模拟输入，保留控件、结果与命令断言；9 项窗口测试及最终两种配置全量回归通过。生产拟合算法未因此修改。

执行：

```powershell
dotnet test ModalTesting.sln --configuration Debug --artifacts-path artifacts/isolated-build
dotnet test ModalTesting.sln --configuration Release --artifacts-path artifacts/isolated-build
dotnet run --project tools/validation/OfflineValidation --configuration Release --artifacts-path artifacts/isolated-build
python -X utf8 tools/validation/check_export_files.py
```

离线工具运行原有六组单/多模态流程，并新增五点共同参考的解析模态叠加输入：120/175 Hz，阻尼 2%/2.5%，P3 采用 −Z。信号由独立的质量/阻尼/刚度频域表达式生成，未调用拟合器生成真值。五点逐项拟合、乱序切换、保存重开及导出均通过；相对柔度误差检查阈值 1e-4。这里只证明测量集合和各点独立拟合的一致性，不表示已识别振型。

产物：

- `artifacts/validation/multi-point/five-point-example.mtproj`：完整五点示例工程，打开时选中 P3。
- 同目录 `point-1.frf` 至 `point-5.frf`、五个参数 CSV、`report.json` 和三张实际 WPF 截图。
- 截图检查 1200×1000 与 940×680：测点表单、应用按钮、选择器和分析结果可见或可纵向滚动，无需操作用户已有窗口。
- Python 独立解析共 **26 个导出文件**，包含五点身份/顺序/方向/坐标/频率/阻尼/带符号系数；原有 H1 **3609 行缺口**仍为空。报告为 `artifacts/validation/assistant/exports-check.json`。

正常 VS Code F5 对应的 `dotnet build ModalTesting.sln --configuration Debug` 已通过，**0 警告、0 错误**；二进制日志为 `artifacts/build-diagnostics/measurements-f5.binlog`。验证前只读确认上次旧调试窗口已退出，本轮未关闭用户进程。这里验证编译及离屏 WPF 运行，未重新验证 VS Code 断点命中。

## 边界与下一步

工程总大小仍为 64 MiB，每项最多 100 条敲击/100 万双通道点。没有删除测量项、批量导出、共享几何节点、采集标签与测点定义的自动一致性检查；未知数据保留为空。0.13.0 及更早程序不能读取格式 8。

下一阶段先定义并验证多 FRF 共享模态参数，检查参考点/方向/频率网格一致性，再恢复相对振型。独立拟合柔度不直接连成物理振型。USB-4431 电压实机、传感器标定与真实敲击仍待设备到位，本轮不扩大硬件验收结论。
