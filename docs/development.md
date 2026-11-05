# 开发环境与工作方式

更新日期：2026-11-05。

## 工作区

使用根目录 `ModalTesting.code-workspace`。共享设置位于 `.vscode`，采用相对路径，便于迁移到其他电脑。仓库文本格式由 `.editorconfig` 和 `.gitattributes` 控制。

“终端 → 运行任务”提供环境检查、Debug 编译、Release 编译、测试、直接运行与 Git 状态。`Ctrl+Shift+B` 默认编译 Debug。

## 当前环境

本机已安装并确认：

| 工具 | 版本 | 用途 |
| --- | --- | --- |
| .NET SDK x64 | 10.0.403 | 构建与调试 |
| .NET / Windows Desktop Runtime | 10.0.14 | 运行 WPF 程序 |
| VS Code | 1.145.0 | 编辑与调试（重启时完成原有待更新版本） |
| C# Dev Kit | 3.40.215 | C# 工程支持 |
| C# 扩展 | 2.160.4 | C# 语言与调试支持 |
| .NET Install Tool | 3.2.0 | 扩展运行时管理 |
| Git | 2.45.2 | 版本管理 |
| Python | 3.14.4 | 开发辅助脚本，非应用运行依赖 |

环境检查使用 Python 标准库，不需要额外安装依赖；因此不依赖本机 PowerShell 的脚本执行策略。

`global.json` 固定 SDK 10.0.403，并允许同一功能带的后续补丁。Desktop 目标为 `net10.0-windows`，四个类库为 `net10.0`。通用编译属性位于 `Directory.Build.props`。

图表采用 [OxyPlot.Wpf 2.2.0](https://www.nuget.org/packages/OxyPlot.Wpf/2.2.0)，仅 Desktop 引用；Core、Storage 和 Numerics 无第三方运行时依赖。测试使用 xUnit。各项目 `packages.lock.json` 纳入版本管理，复核依赖可执行 `dotnet restore ModalTesting.sln --locked-mode`。

采集设备尚未确定，设备 SDK 的运行时与进程位数兼容性仍须在接入前确认。当前不预先绑定 x86/x64 或供应商类型。

## 在新电脑配置

使用 Windows，安装 Git、VS Code 和官方 .NET 10 SDK。SDK 安装渠道示例：

```powershell
winget install --id Microsoft.DotNet.SDK.10 --exact --source winget
code --install-extension ms-dotnettools.csdevkit
```

如果渠道最新 SDK 不在 10.0.4xx 功能带，另行安装 `global.json` 指定的 SDK，或在验证兼容后统一升级仓库 SDK 策略，不要仅删除版本限制。

安装 SDK 后，保存其他工作并完全退出所有 VS Code 窗口，再重新打开本工作区。仅重新加载窗口可能仍保留安装前的 PATH。构建任务使用 `${env:ProgramFiles}/dotnet/dotnet.exe`；如果 SDK 使用自定义位置，应相应调整本机任务配置。

## 编译与运行

在根目录执行：

```powershell
dotnet --version
dotnet build ModalTesting.sln --configuration Debug
dotnet build ModalTesting.sln --configuration Release
dotnet test ModalTesting.sln --configuration Debug
dotnet run --project src/ModalTesting.Desktop --configuration Debug
```

当前可导入 FRF 和 CMP、确认缺失单位、查看四种曲线、频响数据表以及原始/SI 模态参数与多测点系数。支持位移/力 FRF 的局部孤立模态拟合、曲线叠加、残差和质量提示。导入和拟合异步执行，失败或取消保留当前数据及已有结果；成功换入新 FRF 会清除旧拟合。支持 .mtproj 工程新建、保存、另存为与重开，包含未保存提醒。真实采集和多模态拟合尚未实现。

## 断点调试

1. 打开 `src/ModalTesting.Desktop/MainWindow.xaml.cs`。
2. 在 `InitializeComponent();` 行按 `F9` 设置断点。
3. 按 `F5`，选择“模态测试: 桌面调试”。预启动任务会先编译。
4. 命中断点后，`F10` 单步，`F5` 继续，`Shift+F5` 停止调试。

配置使用 C# 扩展的 `coreclr` 调试器。若提示找不到 SDK，先确认重新打开后的终端中 `dotnet --version` 正常；不要把 SDK 路径错误当作项目编译错误。

## 验证范围

现有四个测试项目验证单位与数据约束、FRF/CMP 解析、独立真值的频率和阻尼恢复、质量提示，以及导入/拟合状态和图表数据。工程阶段共 139 项：Core 25、Storage 80、Numerics 15、Integration 19。新增工程往返、无源文件恢复、保存失败保护、严格格式校验和未保存状态测试。集成测试引用 WPF Desktop，需 Windows；它们检查 ViewModel 和图表数据，不等同于鼠标/文件对话框的 GUI 验收。当前证据见[工程保存重开验收](requirements/project-persistence.md)，历史记录见[基础拟合验收](requirements/isolated-mode-fitting.md)与 [CMP 验收](requirements/cmp-import.md)。

`bin`、`obj`、`artifacts` 内的验证缓存和报告均排除在 Git 外；不要提交 SDK、扩展或编译产物。阶段检查记录见 [基础工程验收](bootstrap-validation.md)与 [FRF 导入验收](requirements/frf-import.md)。

VS Code 的 C# 能力与扩展说明见 [官方文档](https://code.visualstudio.com/docs/languages/csharp)。工作区配置方式见 [工作区说明](https://code.visualstudio.com/docs/editing/workspaces/workspaces)。

## 提交与验证

- 在本地按完整的小功能提交，提交前检查变更和对应验证结果。
- 普通算法和格式验证应能在没有硬件的环境执行。
- 真实设备测试显式启动，并记录设备、通道、灵敏度和采样参数。
- 提交源码、规格和固定小样本；原始实验及生成文件另行备份。
- 默认分支为 `main`。远程仓库地址在明确托管位置后设置。

初始目录说明不作为实现完成证据；验收文档应记录实际通过的检查。
