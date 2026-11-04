# 源码模块

五个 C# 项目已加入根目录 `ModalTesting.sln`。Desktop 使用 `net10.0-windows` 和 WPF，其余项目使用 `net10.0`。

Desktop 负责界面和服务装配；Core 定义模型、单位、接口及流程；Numerics、Acquisition、Storage 只引用 Core，通过统一接口协作。

当前 Desktop 实现基础窗口与导航，其余四个类库为可编译的模块边界，尚未填入业务实现。没有引入供应商 SDK 或第三方运行时包。

引入硬件 SDK 时，先确认其 .NET 及进程位数要求；不要让设备供应商类型进入 Core。
