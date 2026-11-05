# 模态测试软件

参考 CutPro 的敲击测试和模态分析流程，独立实现 Windows 桌面软件。

## 当前状态

当前版本 0.10.0，采用 .NET 10 / WPF。在模拟敲击到单模态拟合流程上，新增人工初值的 2—4 阶联合拟合，支持导入位移/力 FRF 和敲击 H1 转换输入，保存各阶参数、曲线、残差与来源。保留 FRF/CMP 导入和 USB-4431 原始电压适配层。Debug/Release 各 375 项测试通过；自动选阶、振型、真实传感器接入和实机验收仍待完成。

V1 目标：真实敲击采集、质量复核、FRF/相干、模态拟合、1D/2D 基础振型，以及工程保存和 FRF/CMP/CSV 导出。采集卡已确定为 NI USB-4431；NI-DAQmx 26.8.0 安装后已通过设备识别与官方自检，电压适配层待实机验证，传感器及标定参数待确认，见[硬件接入记录](docs/hardware/ni-usb-4431.md)。

## 在 VS Code 中打开

打开根目录的 [ModalTesting.code-workspace](ModalTesting.code-workspace)，或在项目目录执行：

```powershell
code ModalTesting.code-workspace
```

安装 `global.json` 指定的 .NET SDK（10.0.403，允许同一功能带的新补丁）及推荐的 C# Dev Kit 扩展，然后打开工作区：

- `Ctrl+Shift+B`：编译解决方案。
- `F5`：选择“模态测试: 桌面调试”，启动程序并支持 C# 断点。
- “终端 → 运行任务 → 项目: 运行桌面程序”：直接运行主窗口。
- “项目: 检查开发环境”：核对工具和 SDK；该检查不替代编译。
- “项目: 测试”：运行 Core、Storage、Numerics、Acquisition 和界面流程的自动测试。

SDK 安装前已经运行的 VS Code 可能仍使用旧 PATH。保存其他工作后，完全退出并重新打开 VS Code。详细安装、运行、调试步骤见[开发环境说明](docs/development.md)。

也可在项目根目录运行：

```powershell
dotnet build ModalTesting.sln
dotnet test ModalTesting.sln
dotnet run --project src/ModalTesting.Desktop
```

## 试用 FRF 导入

1. 按 `F5` 运行，点击“导入 FRF…”或按 `Ctrl+O`。
2. 选择 `data/fixtures/reference/hmc-x-metric.frf`；应导入 5001 点、0—5000 Hz，原始单位为 m/N。
3. 在“模态分析”页设置频段为 1000—3000 Hz 并应用，切换幅值、相位、实部和虚部。
4. 用滚轮缩放、右键拖动、按住左键查看数据点；“数据表”保留完整频段的 SI 数值。
5. 导入 `hmc-x-legacy.frf` 时，必须明确选择原始单位。仅对这个已知配对样例选择 m/N；不要将该选择用于来源不明的文件。

详见[使用说明](docs/user-guide/frf-import.md)、[格式约定](docs/formats/frf.md)和[验收记录](docs/requirements/frf-import.md)。

## 试用 CMP 导入

CMP 使用“导入 CMP…”或 `Ctrl+Shift+O`，可打开 `data/fixtures/reference/hmc-x-metric.cmp` 查看三阶参考结果。CMP 与 FRF 分别保留来源，不自动配对。详见 [CMP 使用说明](docs/user-guide/cmp-import.md)、[格式约定](docs/formats/cmp.md)和[验收记录](docs/requirements/cmp-import.md)。

## 试用基础拟合

基础拟合可导入 `data/fixtures/synthetic/isolated-mode-clean.frf`，保持 350—650 Hz 并点击“拟合当前频段”，应得到约 503.25 Hz、2% 阻尼。操作步骤见[拟合使用说明](docs/user-guide/modal-fitting.md)，适用范围和 109 项测试记录见[拟合验收](docs/requirements/isolated-mode-fitting.md)。

## 保存与重开工程

工程保存使用 Ctrl+S，重开使用 Ctrl+Alt+O；原有 Ctrl+O 继续导入 FRF。工程直接包含数据与结果，不依赖外部源文件仍在原路径。详见[工程使用说明](docs/user-guide/projects.md)、[格式约定](docs/formats/mtproj.md)和[139 项测试及阶段验收](docs/requirements/project-persistence.md)。

## 试用模拟敲击

进入“敲击采集”，保持默认设置并点击“开始模拟敲击”，查看 4096 点力/加速度记录；收起设置并向下滚动可查看完整波形。试用正常、连击、过载场景，接受或拒绝记录，再保存工程并回放。当前回放使用工程内原始电压，不增加重复记录。详见[操作说明](docs/user-guide/simulated-acquisition.md)、[采集架构](docs/architecture/acquisition.md)和[197 项测试及阶段验收](docs/requirements/simulated-acquisition.md)。

## 试用频响与相干

接受两条默认正常敲击，在“频响与相干”点击“计算已接受记录”，查看约 120 Hz 共振与相干。拒绝或撤销一条记录后重新计算，核对平均次数。详见[操作说明](docs/user-guide/impact-spectra.md)、[算法规格](docs/algorithms/impact-spectra.md)和[242 项测试及阶段验收](docs/requirements/impact-spectra.md)。

## 试用敲击频响模态拟合

接受两条默认正常模拟敲击并计算频响后，在“频响与相干”的“局部模态拟合”输入 100—140 Hz，点击“拟合此频段”。当前得到约 119.784 Hz、2.005% 阻尼，复数误差约 5.20%，保留“需复核”提示。保存重开应恢复参数、曲线、残差及来源。详见[操作说明](docs/user-guide/spectral-modal-fitting.md)、[算法规格](docs/algorithms/spectral-modal-fitting.md)和[333 项测试及阶段验收](docs/requirements/spectral-modal-fitting.md)。

## 试用多模态联合拟合

导入 `data/fixtures/synthetic/overlapping-modes.frf`，进入“多模态分析”，使用 350—650 Hz 和初值 `470, 530`，应得到约 480 Hz / 2%、520 Hz / 1.8%。支持 2—4 阶、相邻模态复核和保存重开。详见[操作说明](docs/user-guide/joint-modal-fitting.md)、[算法规格](docs/algorithms/joint-modal-fitting.md)及[375 项测试与验收记录](docs/requirements/joint-modal-fitting.md)。

## USB-4431 原始电压接入

进入“硬件电压”页点击“刷新设备”。未连接采集卡时显示未连接状态，模拟采集和回放仍可使用。连接后可选择两路输入，采集固定点数的原始电压，核对实际采样率并保存工程。当前固定 ±10 V、IEPE 关闭；只记录 V，实机验收及传感器标定接入仍待完成。详见[使用说明](docs/user-guide/hardware-voltage.md)和[接入与实机验收清单](docs/hardware/voltage-acquisition.md)。

0.10.0 写入 `.mtproj` 版本 6，仍可读取版本 1—5。旧程序不能读取版本 6，需继续使用旧程序时请另存副本。

## 目录入口

| 路径 | 用途 |
| --- | --- |
| [src](src/README.md) | 五个源码模块的职责和依赖 |
| [tests](tests/README.md) | 自动验证与待实现的验证范围 |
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

M1 已贯通；M2 已打通模拟采集、频响和局部模态拟合，并具备 USB-4431 原始电压接入基础。用户已确认 0.9.0 模拟流程手动验收；0.10.0 完成人工初值的 2—4 阶联合识别及独立合成验证，下一步验收多模态页面，再推进候选/稳定性辅助和结果导出。拿到设备后先验收采样、启停、断线恢复与保存，再确认传感器标定并接入真实敲击及 FRF。离线验证不代表真实设备验收，完整模态分析、多测点、真实采集和硬件验证仍是 V1 发布的必要条件。

详见[实施规划](analysis/复刻项目实施规划.md)及[开发环境说明](docs/development.md)。
