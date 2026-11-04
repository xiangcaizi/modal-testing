# 开发环境与工作方式

初始化日期：2026-11-04。

## 工作区

使用根目录 `ModalTesting.code-workspace`。共享设置位于 `.vscode`，采用相对路径，便于迁移到其他电脑。仓库文本格式由 `.editorconfig` 和 `.gitattributes` 控制。

可从“终端 → 运行任务”选择环境检查、Git 状态。当前环境检查是工具清单，.NET SDK 缺失会明确提示；任务执行成功不表示软件已具备编译条件。

## 当前环境

已确认 Git 2.45.2、VS Code 1.143.0 和 Python 3.14。尚未找到可用的 .NET SDK；C# Dev Kit 已添加到推荐列表，尚未自动安装。

环境检查使用 Python 标准库，不需要额外安装依赖；因此不依赖本机 PowerShell 的脚本执行策略。

拟采用 C# + WPF。目标运行时需根据采集设备 SDK 确认；届时生成 `global.json`、解决方案和项目文件，并增加真实可用的编译/测试/调试任务。当前目录仅为初始工程骨架。

VS Code 的 C# 能力与扩展说明见 [官方文档](https://code.visualstudio.com/docs/languages/csharp)。工作区配置方式见 [工作区说明](https://code.visualstudio.com/docs/editing/workspaces/workspaces)。

## 提交与验证

- 在本地按完整的小功能提交，提交前检查变更和对应验证结果。
- 普通算法和格式验证应能在没有硬件的环境执行。
- 真实设备测试显式启动，并记录设备、通道、灵敏度和采样参数。
- 提交源码、规格和固定小样本；原始实验及生成文件另行备份。
- 默认分支为 `main`。远程仓库地址在明确托管位置后设置。

初始目录说明不作为实现完成证据；验收文档应记录实际通过的检查。
