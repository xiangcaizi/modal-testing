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

采集设备已确定为 NI USB-4431。本机 NI-DAQmx 26.8.0 已安装，独立的 .NET 10 x64 探针已通过 C API 完成设备查询与官方自检，见[硬件接入记录](hardware/ni-usb-4431.md)。0.8.0 在 Acquisition 中加入 Windows x64 的 C API 电压适配层，原生边界可替换，自动测试不加载 NI 驱动。设备枚举按用户点击触发，启动程序不自动创建采集任务。实机验收仍待完成，见[电压接入说明](hardware/voltage-acquisition.md)。NI 安装包与缓存位置见[缓存迁移说明](hardware/ni-cache-migration.md)。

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

当前 0.8.0 支持 FRF/CMP 导入、单位确认与 SI 显示、局部位移/力模态拟合、图表与残差、工程保存重开、模拟敲击与回放、平均 H1 与相干。新增独立 USB-4431 电压页及工程记录，格式版本 4 向后兼容读取版本 1/2/3。后台操作可取消，失败保留已有完整数据。硬件采集尚待实机验收，真实传感器标定/敲击接入和多模态拟合尚未实现。

## 断点调试

1. 打开 `src/ModalTesting.Desktop/MainWindow.xaml.cs`。
2. 在 `InitializeComponent();` 行按 `F9` 设置断点。
3. 按 `F5`，选择“模态测试: 桌面调试”。预启动任务会先编译。
4. 命中断点后，`F10` 单步，`F5` 继续，`Shift+F5` 停止调试。

配置使用 C# 扩展的 `coreclr` 调试器。若提示找不到 SDK，先确认重新打开后的终端中 `dotnet --version` 正常；不要把 SDK 路径错误当作项目编译错误。

## 验证范围

现有五个测试项目共 242 项：Core 48、Storage 112、Numerics 28、Acquisition 20、Integration 34。新增块边界、预触发、数据缺失、停止、独立模拟响应真值、回放一致性、历史标定保护、复核、采集工程往返及版本兼容。集成测试引用 WPF Desktop，需 Windows；包含 ViewModel、图表、STA 窗口加载和表格双向绑定，不等同于鼠标/文件对话框 GUI 验收。新增独立 DFT/Parseval、延迟相位、谱加权、相干下降及谱结果保存与失效验证。当前证据见[频响与相干验收](requirements/impact-spectra.md)、[模拟采集与回放验收](requirements/simulated-acquisition.md)，历史记录见[工程验收](requirements/project-persistence.md)、[基础拟合验收](requirements/isolated-mode-fitting.md)及 [CMP 验收](requirements/cmp-import.md)。

`bin`、`obj`、`artifacts` 内的验证缓存和报告均排除在 Git 外；不要提交 SDK、扩展或编译产物。阶段检查记录见 [基础工程验收](bootstrap-validation.md)与 [FRF 导入验收](requirements/frf-import.md)。

VS Code 的 C# 能力与扩展说明见 [官方文档](https://code.visualstudio.com/docs/languages/csharp)。工作区配置方式见 [工作区说明](https://code.visualstudio.com/docs/editing/workspaces/workspaces)。

## 提交与验证

- 在本地按完整的小功能提交，提交前检查变更和对应验证结果。
- 普通算法和格式验证应能在没有硬件的环境执行。
- 真实设备测试显式启动，并记录设备、通道、灵敏度和采样参数。
- 提交源码、规格和固定小样本；原始实验及生成文件另行备份。
- 默认分支为 `main`。远程仓库地址在明确托管位置后设置。

初始目录说明不作为实现完成证据；验收文档应记录实际通过的检查。
