# 模态测试软件

参考 CutPro 的敲击测试和模态分析流程，独立实现 Windows 桌面软件，采用 .NET 10 / WPF。

## 当前版本：0.54.0

单响应高级识别增加命名分析版本：保留扫描、候选依据、重构及精修，载入副本试参；人工配对比较参数，叠加重构与残差，并查看同一扫描下候选推荐状态的变化原因。不同来源禁止叠加，不同频段不外推。见[操作与对照边界](docs/user-guide/single-analysis-versions.md)。

当前写入工程 **v30**，兼容读取 v1—29，旧工程保存时另存；0.53 及更早程序不能打开 v30。多参考精修、统计置信区间和高噪声识别改进仍待后续实现。

0.53 的候选复核与兼容说明：

单响应高级识别增加候选质量复核、按稳定链整理、分类筛选和局部依据图。默认严格推荐；核对适用条件后可启用局部噪声规则，全部候选和人工选择仍保留。旧扫描主动评估后才改变规则。见[候选操作](docs/user-guide/single-candidate-review.md)与[45 例规则对照](docs/algorithms/single-candidate-review.md)。

0.53 写入工程 **v29**，兼容读取 v1—28，旧工程保存时另存；0.52 及更早程序不能打开 v29。新规则减少了部分误检，但中高噪声下仍可能全部不推荐，噪声规则也可能增加遗漏，不能当作准确度升级开关。

0.52 的精修与兼容说明：

单条频响的高级识别新增普通精修、H1 噪声加权精修、前后曲线及独立的同批数据质量复核。固定步骤栏提示待扫描/待重构状态，支持取消、收起设置与直接定位；已有精修时默认导出精修参数，原扫描和重构仍可单独导出。见[单响应操作](docs/user-guide/single-response-refinement.md)与[算法及 21 组独立验证](docs/algorithms/single-response-refinement.md)。

0.52 写入工程 **v28**，兼容读取 v1—27，旧工程保存时另存；0.51 及更早程序不能打开 v28。扫描候选仍可能遗漏或多选，精修不自动确定模态数。单响应命名版本已在 0.54 补齐。

以下为既有功能和对应版本记录：

0.51 新增精修后的局部质量复核：比较前后残差、噪声比、频率和阻尼变化，保留局部变差、覆盖不足及停止原因等提示。候选默认按匹配链整理，可展开全部阶次；折叠和筛选保持手工勾选。工程仍为 v27，主结果、命名版本和精修 CSV 同步支持派生复核。见[操作说明](docs/user-guide/refinement-review.md)与[独立时域验证](docs/algorithms/refinement-review.md)。

18 组时域训练/验证案例使用独立记录，先计算 H1，再冻结选择并精修，最后在另一组数据上评价。三个低噪声完整模型的两条响应均改善；部分模型仍会出现一条响应变差，持续相干干扰仍可能误通过。界面明确标注“同批数据复核”，没有将其冒充独立实验结论。

0.50 的共享极点候选复核继续可用：分开显示跨阶稳定、整段质量及局部 H1 噪声依据，提供“满足推荐 / 待复核 / 不推荐”筛选、逐响应原因和局部曲线。默认严格推荐；显式确认适用条件后可启用局部噪声规则。见[候选操作](docs/user-guide/shared-candidate-review.md)与[24 例盲测及边界](docs/algorithms/shared-candidate-review.md)。

0.50 写入 v27。0.50 的频域基准中，三个中等噪声案例从各推荐零个改善为两个、两个、一个（每例四个真模态），最高噪声仍有遗漏；低噪声下局部噪声规则可能更保守。可分辨的共振形相干干扰仍能误通过，推荐不代表真实模态确认。

0.49 的 H1 质量依据及共享极点参数精修继续可用：区分实际段数和估计有效平均数，支持等通道或 H1 输出噪声对角加权精修，并保留原扫描、重构和前后比较。适用 1—8 个已重构极点、最多 4 万复数频点；不是完整 MLE，不提供置信区间。见[精修操作](docs/user-guide/shared-modal-refinement.md)。

0.48 的矩阵 pLSCF 增加重复模态组跟踪、参与秩和平均子空间重叠依据，支持整组勾选与联合重构。组证据不足、匹配歧义或占满参考空间时明确提示，不自动确认物理模态数。见[重复模态组操作](docs/user-guide/repeated-modal-groups.md)与[算法边界](docs/algorithms/repeated-modal-groups.md)。

0.48 同时补齐共享 LSCF 幅值/相位/实部/虚部、共用频率游标、候选定位及参数提前校验。命名版本允许仅改频响项显示名称后载入工作副本，仍严格核对实际频响、测点、方向与来源。该阶段工程格式为 v25；升级后原命名版本、A/B 对比和历史 CSV 继续可用。见[分析版本操作](docs/user-guide/analysis-versions.md)。

本版在“信号后处理 → 质量检查”增加背景诊断与跨记录对比：设置静置基线，比较原始电压、换算值和 PSD，核对传感器与采集条件后显示变化率。基线参数随工程保存，重开后从归档记录复算；不自动滤波。见[背景诊断使用说明](docs/user-guide/signal-background.md)。

本版统一 H1 到模态分析的来源、跳转和导出：支持“加入工程并进入模态分析”，保留原始 H1 与相干 CSV，修正报告图表来源；共同模态排除空白项。见[流程一致性修复与验证](docs/requirements/frequency-consistency.md)。

- 新工程默认“信号测量”：通道配置 → 采集 → 后处理 → 保存/导出，无需激励点。需要分析输入与输出时切换“频响与模态”。
- 原“测量项”在界面中明确为“频响项”。后处理与侧栏共用“频响与相干”页面，保存 H1 后可结束，也可按需进入模态拟合。见[本版流程与验证](docs/requirements/separated-workflows.md)。

- 新增“删除当前项”：在顶部选择频响项后删除并确认。保留其他项和原始信号文件，移除关联连线与失效共同模态结果；最后一项删除后建立空白项。详见[频响项操作](docs/user-guide/multi-point-projects.md)。

- 新采集统一从“信号采集”开始；物理输入、传感器、AC/DC 和 IEPE 集中在“通道与传感器”配置。外部默认耦合及旧固定点数采集入口已移除。
- 正式软件不再提供演示信号、模拟敲击或场景接口。生成器仅编译到开发测试工具；历史非实测记录保留来源标识并可继续读取。
- 长记录概览按统一时间宽度保留极值，不依赖 USB 数据块大小，修复前段稀疏、后段密集的显示。缩放后读取对应原始样本，统计及频谱继续使用原始数据。
- 新增多尺寸 EXE、窗口、任务栏图标。旧工程中的固定点数电压与敲击记录可查看、回放和保存，对应导航仅在有旧数据时出现。
- 输入量程由设备适配能力约束；USB-4431 为固定 ±10 V，不提供虚假的可调增益。其他型号仍需独立适配。

版本说明与验证见[统一采集与波形概览](docs/requirements/unified-workbench.md)。本版不自动过滤 50 Hz，也不改写原始测量；可追溯滤波为后续工作。背景诊断只提供观察指标，不能据此确认传感器或接线故障。

0.38.0 增加频响草稿与工作位置恢复：Ctrl+S 保存未完成参数、敲击复核及已有 H1；切换记录后可继续。页面明确区分加入工程和写入磁盘。见[本版保存恢复说明](docs/requirements/workbench-recovery.md)。

## 打开软件

完整解压 [Windows x64 免安装包](artifacts/packages/ModalTesting-0.53.0-win-x64.zip)，打开 [ModalTesting.Desktop.exe](artifacts/packages/ModalTesting-0.53.0-win-x64/ModalTesting.Desktop.exe)。程序自带 .NET 运行时，NI-DAQmx 驱动单独安装。不要只复制 EXE。

更新前保存工程并关闭旧版，将新版解压到新目录。原始信号先保存在录制时选择的位置；Ctrl+S 归档到工程旁的同名 `.data` 文件夹。移动工程时同时携带 `.mtproj` 与该文件夹。详见[免安装包说明](docs/user-guide/portable-package.md)。

## 实测工作流程

1. 进入“信号采集”，刷新并选择采集设备。
2. 打开“通道与传感器”，核对物理输入、名称、传感器标定、AC/DC 和 IEPE，应用并保存工程。
3. 设置请求采样率，选择新文件并开始。内部 IEPE 启用后等待 5 秒才开始记录；停止时主动关闭供电。
4. 点击“停止并保存”，进入“信号后处理”。选择通道及时间范围，计算时域、FFT、功率谱、PSD、统计量，或比较已保存区段。
5. 普通信号测量到此即可保存和导出。需要频响时点击“频响与相干 →”，选择力参考和加速度响应；敲击实验先识别并复核，再计算 H1 与相干。
6. 选择有效频段；只保存频响时点“加入工程”，继续拟合时点“加入工程并进入模态分析 →”。再按 Ctrl+S 归档。单模态与多模态使用“当前频响项”，共同模态使用多个有效频响项。

没有采集卡时，可打开已有记录、工程或导入 FRF/CMP 继续分析；不能生成新的采集记录。软件不会自动以合成信号替代硬件。

USB-4431 当前支持 1—4 路同步电压输入、1000—102400 Hz 请求采样率、固定 ±10 V、逐通道 AC/DC 与 IEPE 关闭或 2.1 mA。通道列表可重排，驱动按物理输入编号创建任务后恢复逻辑顺序。双通道连续录制与通道对调已有实机记录；传感器背景异常、幅相精度与长期实机运行仍需独立验收。设备发现不等于已适配其他采集卡。

## 功能与使用说明

| 功能 | 文档 |
| --- | --- |
| 原始信号录制、灵敏度换算、时域与频谱 | [连续信号](docs/user-guide/continuous-signals.md) |
| 通道总表、传感器身份与三轴分量 | [传感器档案](docs/user-guide/sensor-catalog.md) |
| 敲击识别、质量复核与 H1 | [连续记录敲击](docs/user-guide/recorded-impacts.md) |
| 连续多响应 H1、相干与来源追溯 | [多响应 H1](docs/user-guide/continuous-h1.md) |
| 模态拟合、自动候选、扰动检查 | [统一模态分析](docs/user-guide/unified-modal-analysis.md) |
| 多测点共同模态与相对振型 | [共同模态](docs/user-guide/shared-modal-fitting.md) |
| 工程、原始数据归档与缺失定位 | [工程保存](docs/user-guide/projects.md) |
| FRF/CMP 导入、CSV 与曲线导出 | [FRF](docs/user-guide/frf-import.md)、[CMP](docs/user-guide/cmp-import.md)、[导出](docs/user-guide/result-export.md) |

后处理不修改原始电压文件；文件校验通过不等于信号质量合格。当前不支持 CMP 导出、多轴完整振型、任意 CSV/TDMS 原始信号导入、实时触发录制或自动分卷。

## 在 VS Code 中开发

打开 [ModalTesting.code-workspace](ModalTesting.code-workspace)，安装 `global.json` 指定的 .NET SDK 和推荐的 C# Dev Kit 扩展。环境说明见[开发环境](docs/development.md)。

- `Ctrl+Shift+B` 编译，`F5` 启动桌面调试。
- “项目: 测试”执行离线自动验证。
- “项目: 发布免安装包”生成自带运行时的 Windows x64 包；正式发布要求干净的源码提交，并在压缩前和解压后执行独立自检。

```powershell
dotnet build ModalTesting.sln
dotnet test ModalTesting.sln --artifacts-path artifacts/isolated-build
dotnet run --project src/ModalTesting.Desktop
```

开发侧合成输入位于 `tests/Shared/Acquisition` 和验证工具，正式采集程序集不包含这些生成器。发布自检只生成隔离的固定测试文件，不枚举或开启 NI 设备，不读写用户日常工作区。离线验证不替代真实设备验收。

## 目录与资料

| 目录 | 内容 |
| --- | --- |
| [src](src/README.md) | 五个源码模块 |
| [tests](tests/README.md) | 自动测试与开发专用输入 |
| [docs](docs/README.md) | 使用、算法、格式和历史验收记录 |
| [data](data/README.md) | 参考与测试样例 |
| [tools](tools/README.md) | 环境、验证、图标生成与发布工具 |
| [material](material/README.md) | 原始参考资料清单 |
| [analysis](analysis/README.md) | 参考分析与项目规划 |
| [artifacts](artifacts/README.md) | 本地生成的记录、验证报告及发布包 |

原始参考压缩包、实测大文件和构建产物不纳入 Git，需要独立备份。版本历史与阶段验收保留在 `docs/requirements`，其中旧版操作说明不代表当前界面。
