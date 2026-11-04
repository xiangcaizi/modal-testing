# 源码模块

当前只建立模块目录，尚未生成 C# 项目。目标运行时确认后创建实际项目文件。

Desktop 负责界面和服务装配；Core 定义模型、单位、接口及流程；Numerics、Acquisition、Storage 只引用 Core，通过统一接口协作。
