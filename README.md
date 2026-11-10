# 模态测试软件

参考 CutPro 的敲击测试和模态分析流程，独立实现 Windows 桌面软件。

## 当前状态

0.35.2 修复 USB-4431 对调物理输入或重排通道时报错 -200618：驱动按 AI 编号创建通道，读数恢复到工程的逻辑顺序，灵敏度与记录头保持对应。所有通道创建成功后才配置 IEPE，创建失败不再尝试关闭不存在的通道；断电回读只核对激励来源与零电流。文件格式不变。见[验收记录](docs/requirements/ni-channel-order.md)。

0.35.1 修正灵敏度重新载入后的浮点尾数显示（例如 0.2420 显示为 0.242），保留数值与计算精度，文件格式不变。

0.35.0 支持连续采集逐通道 AC/DC 与 IEPE，供电等待、回读核对、停止/取消主动断电；工程 v17 与带调理记录 v4 保留输入配置。见[直连传感器说明](docs/user-guide/continuous-signals.md)。实机验收继续由用户操作完成。

0.34.0 新增[连续记录敲击识别与复核](docs/user-guide/recorded-impacts.md)：自动候选、过载/连击/衰减筛查、逐次复核、多响应敲击 H1 与模态分析；复核快照随 v16 工程保存。见[本轮验收](docs/requirements/recorded-impacts.md)。

0.33.0 接通连续记录的多响应 H1：选择一个力参考与多个加速度响应，查看频响/相干，选取有效频段加入工程并进行单项或共同模态拟合。工程 v15 保留完整来源及谱数据。见[使用说明](docs/user-guide/continuous-h1.md)与[本轮验收](docs/requirements/continuous-h1.md)。

0.32.0 增加通道总览和工程内传感器档案：可选择已有传感器、解除/移动绑定、移除通道后重新使用，并为三轴传感器建立共用身份的独立分量。字段和总表提示配置问题；宽窄窗口自动调整布局。工程写 v14，旧工程另存保护，原始记录格式不变。见[档案使用说明](docs/user-guide/sensor-catalog.md)与[本轮验收](docs/requirements/sensor-catalog.md)。

0.31.0 完成统一工程保存：Ctrl+S 归档本工程的原始信号、通道换算、备注、区段与上次分析；另存为同时复制原始数据，重开可复算活动记录的上次分析。工程写入 v13，兼容读取 v1—v12。搬移或备份时一同携带 `.mtproj` 和同名 `.data` 文件夹。Release 五个测试项目合计 883 项通过，实际 WPF 归档/重开/缺失定位流程通过，见[工程信号归档验收](docs/requirements/project-signals.md)。

0.30.0 将连续信号链贯通为可变通道：支持添加、移除、重排及物理输入绑定，传感器配置随逻辑通道保留；演示源支持 1—16 路，超过 4 路按组预览，所有启用通道完整写盘。NI 设备发现与支持状态分开，开始前校验通道组合和适配器声明的采样限制。写入工程 v12，新绑定或非两通道记录使用 v3（旧式两通道仍可写 v2），保留旧数据读取及旧工程另存保护。见[本轮验收](docs/requirements/signal-multichannel.md)和[统一规划](docs/architecture/project-acquisition-evolution.md)。

当前版本 0.33.0，采用 .NET 10 / WPF。支持独立连续信号采集、手动停止保存和时域/FFT/功率谱/PSD/统计量后处理。按通道设置传感器灵敏度，结果可用 N、g 或 m/s²；分析方案和 CSV 保留换算参数。支持随缩放读取原始波形细节、图上选段、计算前参数预览，以及读取/分析/导出进度与取消。支持最近记录与备注、自动草稿恢复、计算前保存方案，以及原始文件移动后的身份核对与定位。具备原始电压质量检查、主要频谱峰值、A/B 固定游标及工作区多实例保护。支持保存位置检查、容量预警与低空间受控停止，以及固定缓存的最近 5 秒滚动波形。支持最多 16 个命名区段、2—4 区段统计与频谱比较、分析集合和比较 CSV。新增频段 RMS/均方值/占比与参考变化、频谱参数同步和可放大的独立图表快照。原始记录仍为 `.mtsignal`，保存工程时复制到同名 `.data` 文件夹，以相对路径关联。见[连续信号与灵敏度使用说明](docs/user-guide/continuous-signals.md)。

已有多测点工程、模拟敲击、H1/相干、单/多模态拟合、候选推荐与扰动检查、共同模态和同轴相对振型动画，支持工程保存、FRF/CSV 导出及 PDF/PNG 报告。连续信号的 NI USB-4431 适配器已扩展为 1—4 路原始电压，固定点数“硬件电压”页仍为两路，均为 ±10 V。0.35.0 连续采集可按通道设置 AC/DC 与内部 IEPE 2.1 mA（默认关闭），配置后等待 5 秒再采样，结束时主动断电；固定点数页 IEPE 仍关闭。硬件多通道、真实传感器供电/标定与连续采集实机验收、CMP 导出和多轴完整振型仍待完成。

0.18.0 的 Debug 全量回归 625 项通过，另验证约 236 MB 的一小时双通道合成记录与实际 WPF 界面。详见[本阶段验收](docs/requirements/continuous-signals.md)。

0.19.0 的 Debug 全量回归 655 项通过，灵敏度换算、单位、双通道设置、旧方案兼容及导出另经实际 WPF 自动验证。见[灵敏度换算验收](docs/requirements/signal-sensitivity.md)。

0.20.0 的 Debug 全量回归 686 项通过，新增波形细节、选区与预览、进度/取消的自动检查和长记录 WPF 验证。见[后处理工作台验收](docs/requirements/signal-inspection.md)。

0.21.0 各测试项目合计 704 项通过，7 张实际 WPF 截图验证最近记录、备注、草稿恢复、文件定位和计算前保存方案，数据绑定零错误。见[工作区保存与恢复验收](docs/requirements/signal-workspace.md)。

0.22.0 Debug 全量 720 项通过；9 张实际 WPF 截图验证质量提示、峰值定位、固定游标和多实例保护，绑定错误为 0。见[质量与读数验收](docs/requirements/signal-readings.md)。

0.23.0 Debug 全量 743 项通过。连续采集保障的规则、自动测试和一分钟实时节拍写盘证据见[连续采集保障验收](docs/requirements/signal-capture-health.md)。不需要连接采集卡即可验证低空间、容量查询失败与手动停止；NI 实机验收仍待设备。

0.24.0 五个测试项目合计 774 项通过，9 张实际 WPF 截图验证命名区段、比较与集合恢复，绑定错误为 0；另验证约 236 MB 合成记录中的四个分散区段。见[多区段保存与比较验收](docs/requirements/signal-regions.md)和[分析集合格式](docs/formats/mtsignalset.md)。

0.25.0 五个测试项目最终合计 810 项通过，14 张实际 WPF 截图验证频段指标、参考切换、无效/窄频段、集合复算、参数同步和图表放大，绑定错误为 0；既有多区段离屏流程也已复跑。见[频段定量分析验收](docs/requirements/signal-bands.md)和[计算口径](docs/algorithms/signal-band-power.md)。

0.26.0 Debug / Release 全量各 812 项通过。完成 30 分钟、102400 Hz 双通道真实时间演示写盘：约 2.95 GB、每通道 184,360,960 点，停止重开与全文件校验通过；预览最多 2999 点，回收后托管内存相对一分钟基线增长约 54 KB。新增 Windows x64 免安装包与解压独立自检。见[耐久和交付验收](docs/requirements/reliability-package.md)。

V1 目标：真实敲击采集、质量复核、FRF/相干、模态拟合、1D/2D 基础振型，以及工程保存和 FRF/CMP/CSV 导出。最终采集卡型号未定，通用模型应按设备能力配置。现有实现以 NI USB-4431 为首个适配对象；NI-DAQmx 26.8.0 安装后曾完成设备识别与官方自检，电压适配层仍待实机验证，传感器及标定参数待确认，见[硬件接入记录](docs/hardware/ni-usb-4431.md)。

## 直接运行免安装版

0.35.2 提供 Windows x64 自带 .NET 运行时的发布包。完整解压 [ZIP](artifacts/packages/ModalTesting-0.35.2-win-x64.zip)，或打开已生成文件夹中的 [ModalTesting.Desktop.exe](artifacts/packages/ModalTesting-0.35.2-win-x64/ModalTesting.Desktop.exe)，无需启动 VS Code。不要只复制 exe；NI 驱动仍单独安装。草稿依旧按 Windows 用户保存在本机。见[使用说明](docs/user-guide/portable-package.md)和[本轮验收](docs/requirements/ni-channel-order.md)。

开发侧可在 VS Code 运行“项目: 发布免安装包”，或使用[发布脚本](tools/packaging/README.md)。产物附带版本/依赖清单、第三方许可及 SHA-256，压缩前和解压后均运行独立自检；正式包记录干净的源码提交。

## 在 VS Code 中打开

2026-11-06 完成两轮 UI 优化：流程侧栏、顶部工程操作、统一控件样式，以及模态分析、敲击采集、频响与相干、结构振型的参数侧栏与图表工作区。小窗口保留图表最小可读高度，主要操作固定显示。第二轮 Debug 回归 590 项通过。使用方法见[统一模态分析](docs/user-guide/unified-modal-analysis.md)，设计与验证方法见[工作台界面](docs/architecture/ui-workbench.md)。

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
dotnet test ModalTesting.sln --artifacts-path artifacts/isolated-build
dotnet run --project src/ModalTesting.Desktop
```

## 试用连续信号采集

如需独立录制信号，进入“信号采集”，勾选演示源后选择新文件开始，点击“停止并保存”自动进入“信号后处理”。首次可用默认 4096 Hz，先录制两秒，再选择 4096 点 FFT 计算。没有设备时不会自动使用模拟数据。记录、分析方案和模态工程的区别见[连续信号说明](docs/user-guide/continuous-signals.md)，文件布局见[MTSIGNAL 格式](docs/formats/mtsignal.md)。

## 试用 FRF 导入

1. 按 `F5` 运行，点击“导入 FRF…”或按 `Ctrl+O`。
2. 选择 `data/fixtures/reference/hmc-x-metric.frf`；应导入 5001 点、0—5000 Hz，原始单位为 m/N。
3. 在“模态分析”页设置频段为 1000—3000 Hz 并点击“预览频段”，切换幅值、相位、实部和虚部。
4. 用滚轮缩放、右键拖动、按住左键查看数据点；“输入频响与数值”中的数据表保留完整频段的 SI 数值。
5. 导入 `hmc-x-legacy.frf` 时，必须明确选择原始单位。仅对这个已知配对样例选择 m/N；不要将该选择用于来源不明的文件。

详见[使用说明](docs/user-guide/frf-import.md)、[格式约定](docs/formats/frf.md)和[验收记录](docs/requirements/frf-import.md)。

## 试用 CMP 导入

CMP 使用“导入 CMP…”或 `Ctrl+Shift+O`，可打开 `data/fixtures/reference/hmc-x-metric.cmp` 查看三阶参考结果。CMP 与 FRF 分别保留来源，不自动配对。详见 [CMP 使用说明](docs/user-guide/cmp-import.md)、[格式约定](docs/formats/cmp.md)和[验收记录](docs/requirements/cmp-import.md)。

## 试用基础拟合

当前操作入口和结果保留规则见[统一模态分析](docs/user-guide/unified-modal-analysis.md)。

基础拟合可导入 `data/fixtures/synthetic/isolated-mode-clean.frf`，保持 350—650 Hz，选择单模态并点击“开始拟合”，应得到约 503.25 Hz、2% 阻尼。操作步骤见[统一分析说明](docs/user-guide/unified-modal-analysis.md)，适用范围和 109 项历史测试记录见[拟合验收](docs/requirements/isolated-mode-fitting.md)。

## 多测点工程

顶部“新增测量项”建立空白项，“测点信息”设置名称、编号、方向和米制坐标。已有 FRF 时再次导入会新增项，旧数据和结果保留。CSV 增加测点关联，CMP 和硬件原始电压仍是工程公共内容。见[使用说明](docs/user-guide/multi-point-projects.md)、[数据模型](docs/architecture/measurements.md)及[自动验证记录](docs/requirements/multi-point-projects.md)。

开发侧离线工具生成 `artifacts/validation/multi-point/five-point-example.mtproj`，包含 5 个点的 120/175 Hz 两模态合成数据和已拟合结果。它验证独立测量的保存与关联。0.15.0 另生成 `artifacts/validation/shared-modal/five-point-shared.mtproj`，可直接打开查看五点共同拟合及相对振型，见[共同模态说明](docs/user-guide/shared-modal-fitting.md)。

## 保存与重开工程

工程保存使用 Ctrl+S，重开使用 Ctrl+Alt+O；原有 Ctrl+O 继续导入 FRF。FRF/CMP 和模态结果保存在工程文件内；连续信号归档到同名 `.data` 文件夹，不再依赖导入时的原始路径。搬移工程请同时携带两者。详见[工程使用说明](docs/user-guide/projects.md)、[格式约定](docs/formats/mtproj.md)和[139 项测试及阶段验收](docs/requirements/project-persistence.md)。

## 试用模拟敲击

进入“敲击采集”，保持默认设置并点击“开始模拟敲击”，在右侧查看 4096 点力/加速度记录；小窗口可滚动图表区。左侧“记录复核”查看质量、峰值与记录详情，“采集设置”编辑采样与标定。试用正常、连击、过载场景，接受或拒绝记录，再保存工程并回放。当前回放使用工程内原始电压，不增加重复记录。详见[操作说明](docs/user-guide/simulated-acquisition.md)、[采集架构](docs/architecture/acquisition.md)和[197 项测试及阶段验收](docs/requirements/simulated-acquisition.md)。

## 试用频响与相干

接受两条默认正常敲击，在“频响与相干”点击“计算已接受记录”，查看约 120 Hz 共振与相干。拒绝或撤销一条记录后重新计算，核对平均次数。详见[操作说明](docs/user-guide/impact-spectra.md)、[算法规格](docs/algorithms/impact-spectra.md)和[242 项测试及阶段验收](docs/requirements/impact-spectra.md)。

## 试用敲击频响模态拟合

接受两条默认正常模拟敲击并计算频响后，点击“前往模态分析”，选择单模态，输入 100—140 Hz 并点击“开始拟合”。当前得到约 119.784 Hz、2.005% 阻尼，复数误差约 5.20%，保留“需复核”提示。保存重开应恢复参数、曲线、残差及来源。详见[统一分析说明](docs/user-guide/unified-modal-analysis.md)、[算法规格](docs/algorithms/spectral-modal-fitting.md)和[333 项历史测试及阶段验收](docs/requirements/spectral-modal-fitting.md)。

## 试用多模态联合拟合

导入 `data/fixtures/synthetic/overlapping-modes.frf`，进入“模态分析”，选择多模态，使用 350—650 Hz，点击“自动推荐并拟合”，无需填写初值，应得到约 480 Hz / 2%、520 Hz / 1.8%。支持 2—4 阶、手动初值、扰动检查和保存重开。详见[自动分析说明](docs/user-guide/automatic-modal-analysis.md)、[算法规格](docs/algorithms/automatic-modal-analysis.md)及[420 项测试与验收记录](docs/requirements/automatic-modal-analysis.md)。

开发侧运行 `dotnet run --project tools/validation/OfflineValidation --configuration Release --artifacts-path artifacts/isolated-build` 可生成单/多模态的六组工程、检查报告和界面截图；产物在 `artifacts/validation/assistant/`。常规验收不再要求用户逐项手动试用。

## 导出结果

进入“结果导出”，选择原始 FRF、敲击 H1 或拟合结果，再选择复数曲线、残差比较、参数或检查摘要。曲线支持 FRF/CSV，其余使用 CSV。原始数据可选导出频段，拟合使用已提交频段；导出不改变工程保存状态。见[操作说明](docs/user-guide/result-export.md)、[格式约定](docs/formats/result-exports.md)和[457 项测试与独立文件验证](docs/requirements/result-export.md)。

## USB-4431 原始电压接入

进入“硬件电压”页点击“刷新设备”。未连接采集卡时显示未连接状态，模拟采集和回放仍可使用。连接后可选择两路输入，采集固定点数的原始电压，核对实际采样率并保存工程。当前固定 ±10 V、IEPE 关闭；只记录 V，实机验收及传感器标定接入仍待完成。详见[使用说明](docs/user-guide/hardware-voltage.md)和[接入与实机验收清单](docs/hardware/voltage-acquisition.md)。

0.16.0 写入 `.mtproj` 版本 10，兼容读取版本 1—9；0.15.0 及更早程序不能读取版本 10，需继续使用旧程序时请另存副本。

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

M1 已贯通；M2 已打通模拟采集、频响和模态拟合，并具备 USB-4431 原始电压接入基础。0.11.0 完成候选推荐、固定阶数扰动检查和双模态时域全流程验证。0.12.0 完成 FRF/CSV 导出及往返验证。0.13.0 统一单/多模态入口、来源选择和结果展示。0.14.0 完成测量集合，0.15.0 完成共享频率/阻尼、相对实振型及逐点重构。0.16.0 完成显式结构连线与同轴相对振型动画。0.17.0 完成可追溯的分析报告、PDF 和图表输出；日常回归由开发侧执行，不以用户重复操作作为继续开发门槛。拿到设备后先验收采样、启停、断线恢复与保存，再确认传感器标定并接入真实敲击及 FRF。离线验证不代表真实设备验收，实物结构案例、真实采集和硬件验证仍是 V1 发布的必要条件。

详见[实施规划](analysis/复刻项目实施规划.md)及[开发环境说明](docs/development.md)。

0.16.0 动画示例位于 `artifacts/validation/structure/five-point-animation.mtproj`，打开后选择阶次并点击“播放”；详细说明见[结构与振型动画](docs/user-guide/structure-animation.md)。

0.17.0 报告入口：结果导出 → 选择来源 → 生成报告预览。可输出 PDF、PNG 或附来源清单的图表包，详见[报告使用说明](docs/user-guide/analysis-report.md)。示例为 `artifacts/validation/reports/five-point.pdf`；工程格式保持 v10。
