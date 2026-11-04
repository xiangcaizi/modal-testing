# 模态测试软件

参考 CutPro 的敲击测试和模态分析流程，独立实现 Windows 桌面软件。

## 当前状态

项目已建立 .NET 10 / WPF 基础工程：五个项目、可运行的中文主窗口、VS Code 编译与调试配置。主窗口提供工程概览、敲击采集和模态分析页面入口；采集、文件导入、数值算法和工程保存尚未实现。

V1 目标：真实敲击采集、质量复核、FRF/相干、模态拟合、1D/2D 基础振型，以及工程保存和 FRF/CMP/CSV 导出。硬件型号尚未确定。

## 在 VS Code 中打开

打开根目录的 [ModalTesting.code-workspace](ModalTesting.code-workspace)，或在项目目录执行：

```powershell
code ModalTesting.code-workspace
```

安装 `global.json` 指定的 .NET SDK（10.0.403，允许同一功能带的新补丁）及推荐的 C# Dev Kit 扩展，然后打开工作区：

- `Ctrl+Shift+B`：编译五个项目。
- `F5`：选择“模态测试: 桌面调试”，启动程序并支持 C# 断点。
- “终端 → 运行任务 → 项目: 运行桌面程序”：直接运行主窗口。
- “项目: 检查开发环境”：核对工具和 SDK；该检查不替代编译。

SDK 安装前已经运行的 VS Code 可能仍使用旧 PATH。保存其他工作后，完全退出并重新打开 VS Code。详细安装、运行、调试步骤见[开发环境说明](docs/development.md)。

也可在项目根目录运行：

```powershell
dotnet build ModalTesting.sln
dotnet run --project src/ModalTesting.Desktop
```

## 目录入口

| 路径 | 用途 |
| --- | --- |
| [src](src/README.md) | 五个源码模块的职责和依赖 |
| [tests](tests/README.md) | 计划中的自动验证范围 |
| [docs](docs/README.md) | 实施中维护的需求、架构、算法和使用说明 |
| [data](data/README.md) | 固定样例、演示工程和本地实测数据 |
| [tools](tools/README.md) | 开发环境、资料和验证辅助工具 |
| [material](material/README.md) | 原始参考资料的来源和完整性记录 |
| [analysis](analysis/README.md) | 已完成的参考分析与项目规划 |
| [artifacts](artifacts/README.md) | 自动生成的报告和交付文件 |

## 数据和版本管理

文档、配置、源代码和少量固定样例纳入 Git。原始 CutPro 压缩包、提取目录、真实测量大文件和构建产物保留在本地，并通过 `.gitignore` 排除；它们需要独立备份。仓库初始配置不设置远程地址。

[material/manifest.json](material/manifest.json) 记录原包的大小及 SHA-256。[样例清单](data/fixtures/reference/manifest.json) 记录所选 FRF/CMP 的原包路径与校验值。参考样例是外部测量/拟合结果，不等同于本项目的算法真值。

## 下一里程碑

建立验收矩阵与数据模型，并实现“导入 FRF → 显示曲线 → 选择频段 → 基础拟合 → 保存重开”。目前目录中的说明文件用于确定职责，实际功能状态以代码和验收记录为准。

详见[实施规划](analysis/复刻项目实施规划.md)及[开发环境说明](docs/development.md)。
