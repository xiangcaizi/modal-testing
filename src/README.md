# 源码模块

五个 C# 项目已加入根目录 `ModalTesting.sln`。Desktop 使用 `net10.0-windows` 和 WPF，其余项目使用 `net10.0`。

Desktop 负责界面和服务装配；Core 定义模型、单位、接口及流程；Numerics、Acquisition、Storage 只引用 Core，通过统一接口协作。

当前 Core 实现不可变频响、参考模态参数、局部拟合结果及单位定义；Storage 实现 FRF/CMP 解析；Numerics 实现孤立模态复数拟合；Desktop 实现导入与拟合流程、交互图表、残差和参数/系数表。Acquisition 仍为模块边界。Desktop 使用 OxyPlot 绘图，没有引入供应商 SDK。

引入硬件 SDK 时，先确认其 .NET 及进程位数要求；不要让设备供应商类型进入 Core。

0.5.0 新增 Core 工程快照、Storage 工程 JSON 读写及 Desktop 保存状态与重开流程。工程内保存数据副本，原始来源路径只用于说明；不引入 Storage → Numerics 或 Storage → Desktop 依赖。
