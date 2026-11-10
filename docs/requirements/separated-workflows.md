# 0.37.0 信号测量与频响模态流程分离

日期：2026-11-10。针对普通测量仍显示激励/响应配对、频响入口与模态顺序不清楚的问题，调整桌面工作流程。

这是 0.37.0 的历史验收记录。0.38.0 已新增草稿随工程保存及工作位置恢复，当前行为见[保存恢复说明](workbench-recovery.md)。

## 行为

- 新工程默认“信号测量”，导航只显示工程概览、信号采集、信号后处理；存在旧电压数据时仍提供旧记录查看。无需填写激励点或建立频响项即可计算、导出、保存并重开信号分析。
- 工程概览可切换“频响与模态”。侧栏按采集、后处理、频响与相干、模态分析、共同模态、结构振型和导出排列。旧敲击导航仅在有对应数据时显示。
- 旧界面“测量项”明确为“频响项”：每项一对激励与响应，同一工程可有多项。普通测点、方向、传感器随通道配置；文件内部 Measurement 模型和兼容性保持不变。
- 原 H1 弹窗改为频响页面，信号后处理和侧栏使用同一页面。来源区分当前信号选段、已保存 H1、导入 FRF 和旧敲击，避免混用数据。
- H1 草稿使用准备时的设置快照，切页保留，替换已有结果/候选需确认；切换原始记录或工程时清除。已保存来源独立、只读。
- “保存频响项”停留在频响页，不自动拟合。Ctrl+S 完成工程与原始信号归档，随后可选择“进入模态分析”。导入 FRF 先查看频响；不从 FRF 虚构相干。
- 本轮不改变算法、原始数据或存储格式；不增加多输入 MIMO 或新的设备适配。

## 自动验证

Release 集成测试 **187 项全部通过**。覆盖普通信号独立完成并重开、草稿切页保留、忙碌保护、替换取消/确认、原始记录切换清理、频响保存不强制拟合、已保存来源独立、导入 FRF 和旧敲击来源切换。

实际 WPF 离屏验证覆盖 1200、900、760 像素窗口，检查新建普通流程、后处理、H1 设置/曲线/保存、来源恢复、模态入口及旧数据。检查来源选择器、最小图表高度、数据绑定错误、原始文件哈希和硬件调用数。验证不操作用户窗口，也不使用日常工作区文件。

```powershell
dotnet test tests/ModalTesting.Integration.Tests --configuration Release --artifacts-path artifacts/isolated-build
dotnet run --project tools/validation/OfflineValidation --configuration Release --artifacts-path artifacts/isolated-build -- --separated-workflows
```

结果目录：`artifacts/test-results/20261110-workflow-final`、`artifacts/validation/separated-workflows`。本轮没有连接硬件；实机噪声及幅相精度不在本次验证范围。

发布脚本在实际发布目录和 ZIP 解压目录分别执行离线自检，报告随 `artifacts/packages/ModalTesting-0.37.0-win-x64.validation.json` 保存。
