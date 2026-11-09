# WPF 工作台界面

0.28.0 修正 0.27 信号页折叠顶部工具栏带来的导航跳变。工程名称和操作常驻，等高上下文栏在模态测量与独立信号记录之间切换；测量选择器仅在模态页操作。进度和错误位于左侧导航旁的内容容器内，出现/消失不改变导航坐标。信号任务离开所属页面时提供全局停止/取消，避免操作入口消失。详见[上下文验收](../requirements/workspace-context.md)。

0.27.0 增加信号任务上下文工具、可折叠导航/参数栏、参数与双图分隔线、紧凑窗口单图布局、分通道实时预览和文件位置入口。图表直接占用可用空间，区段频谱不再嵌套滚动。窗口首次创建时约束到系统工作区。详见[信号工作台验收](../requirements/signal-ui.md)。沿用 UI UX Pro Max 的 WPF 弹性布局、键盘可达和反馈建议；具体流程依据本项目界面审查。

0.25.0 将“区段与对比”中同时堆叠的内容分为“区段管理 / 频段指标 / 完整统计 / 频谱叠加”四个下拉视图，集合操作与计算/取消仍固定。频段页展示上下限、参考项、实际频点和就地错误；表格保留单位与横向滚动。同步操作预先说明参数和受影响数量，全部目标验证通过才更新。频谱页可打开独立、可调整大小的结果快照窗口，保留打开时的来源、参数、曲线和频段；不妨碍主页面继续计算，Esc 可关闭。沿用 UI UX Pro Max 的 WPF 弹性 Grid 尺寸以及键盘/反馈/溢出建议，没有增加控件库。940×680 主窗口仍通过滚动查看完整内容，放大窗口提供更完整的绘图区。14 张离屏截图、绑定检查与独立快照用例见[频段验收](../requirements/signal-bands.md)。

0.23.0 采集页增加容量状态、预计可录制时长、明确的结束保存状态及最近 5 秒滚动波形。沿用 UI UX Pro Max 的 `progress cancellation background --stack wpf` 中后台进度与 UI 线程更新建议，按项目需求增加只保留最新快照的通知合并，避免 UI 堵塞时缓存堆积。容量提示同时提供文字和底色；长路径单行省略并可查看完整值；开始/停止按钮固定在图表滚动区外。规则与证据见[连续采集保障](../requirements/signal-capture-health.md)。

0.20.0 信号后处理加入可见区间波形读取、图上选段和时间输入联动、参数预览、字段错误及处理进度。图表轴事件经 140 ms 防抖调度，变更立即取消旧请求；切换页面解除订阅，结果按请求代次检查。Shift 拖动与显式开关共用选择入口，另保留键盘时间输入及可见范围按钮。小窗口下图表与说明一起滚动，计算/取消保持固定。验证见[后处理工作台验收](../requirements/signal-inspection.md)。

2026-11-06，第一轮界面优化覆盖主窗口、流程导航和统一模态分析页；第二轮扩展到敲击采集、频响与相干、结构振型。其余页面使用公共控件样式，详细布局暂沿用原实现。

## 设计依据

采用 [UI UX Pro Max](https://github.com/nextlevelbuilder/ui-ux-pro-max-skill)，固定上游版本 `b7d5353e0130feb8c5574ef1251f8a1db1873ccb`。通过 skill-installer 安装 `.claude/skills/ui-ux-pro-max` 到本机 `C:/Users/admin/.codex/skills/ui-ux-pro-max`，包含 SKILL.md、references、data 和 scripts。技能不作为应用运行依赖，也不纳入软件发布包。

实际查询：

- `scientific instrument dashboard --design-system`：命中音乐产品的色彩和字体，弃用该结果。
- `analytics dashboard --design-system --density 8 --motion 1 --variance 3`：采用分析仪表盘的蓝色强调、简洁网格和紧凑信息层级；其中营销网站结构、外部字体及网页滚动动画不适用。
- `layout resource dictionaries --stack wpf`：采用共享 ResourceDictionary、Grid 布局、应用内资源地址的建议。

以下是结合现有工程确定的设计，不是技能自动生成结果的原样复制：中文使用本机 Microsoft YaHei UI / Segoe UI；浅色工作区、深蓝导航、白色数据区；固定操作按钮、可滚动参数与结果。没有引入额外控件库或字体下载。

## 实现

- `src/ModalTesting.Desktop/Themes/Workbench.xaml`：颜色语义、按钮状态、输入控件、表格、标题、导航和键盘焦点样式。
- MainWindow 的导航按工作流程排列，通过原有 SelectedTab 值选择页面。原页面索引保持兼容，包含导入后的自动跳转、导出跳转和振型动画离页停止。
- 主窗口顶部放工程打开/保存、FRF/CMP 导入和当前测量选择；忙碌时显示操作进度及取消入口。状态栏长文本可通过提示查看全文。
- ModalAnalysisView：左侧分析参数独立滚动，拟合/自动推荐/清除固定在底部；右侧显示质量提示、参数表、拟合叠加与残差。完整输入、结果来源和扰动检查通过展开区查看。
- 数值列保留不换行文本、最小列宽及完整值提示。小窗口允许数据表横向滚动，避免截断科学计数法。绘图使用网格、带单位坐标和实线/虚线区分输入与拟合。
- 单模态按钮为“开始拟合”，联合手动入口为“使用初值拟合”。两者继续调用原有 RunAnalysisCommand；自动推荐继续调用 AutoAnalysisCommand。
- 进入分析页、切换来源/方法/测量项时回到结果摘要；点击预览频段会定位输入预览。视图代码只负责滚动位置和事件订阅生命周期。
- 主题在窗口和分析控件内分别合并，独立控件测试、离屏渲染与正常启动均能解析资源。

数值计算、原始数据、结果有效性、工程格式 v10 和硬件接入策略没有变更。本轮为浅色桌面界面，不包含深色或系统高对比主题的完整适配。

## 验证方式

`tools/validation/OfflineValidation` 增加 `--ui` 模式，使用真实 WPF 控件离屏运行；不操作用户已打开的窗口。

```powershell
dotnet build tools/validation/OfflineValidation/OfflineValidation.csproj --artifacts-path artifacts/isolated-build
dotnet artifacts/isolated-build/bin/OfflineValidation/debug/OfflineValidation.dll --ui
```

该模式检查九个页面的导航映射、空输入禁用、忙碌保护、单/联合拟合、FRF/H1 切换、无效频段保留旧结果、测量切换、保存重开及绑定错误。截图和证据写入 `artifacts/validation/ui-workbench/`。

布局覆盖 940×680、1200×820、1440×900 逻辑尺寸，另输出 144 DPI 位图。它验证 WPF 布局及渲染，不等同于真实多显示器 DPI 切换、系统高对比模式或实机采集验收。

本轮验证：Debug 回归 589 项全部通过（Core 111、Storage 265、Numerics 64、Acquisition 47、Integration 102）。界面交互细化后另复跑 Integration；正常 Debug/F5 构建 0 警告、0 错误。`--ui` 产生 21 张实际 WPF 截图，绑定错误为 0，核对了 503.25 Hz 单模态、480/520 Hz 联合结果及约 119.784 Hz 的模拟 H1，并保留 H1 质量复核提示。TRX 位于 `artifacts/test-results/ui-workbench/`。

受限执行环境首次阻断了测试宿主的本机通信；改用正常权限后通过。验证不需要用户手动重复操作，也没有重启用户的 VS Code 会话。

## 第二轮：采集、频谱和振型

继续应用 UI UX Pro Max。`keyboard navigation layout --stack wpf` 命中原生控件键盘语义、InputBindings 和 Grid 弹性尺寸建议。本轮保留既有快捷键及原生 TabControl / Slider 行为，补齐输入、图表和滑块的可访问名称。`progressive disclosure forms --domain ux` 及一次收窄后的 `progressive disclosure --domain ux` 均未命中相关条目，因此没有引用它们作为分组依据；记录/设置、曲线/数据的分组由实际操作流程确定。

- 敲击采集：顶部固定模拟场景、开始、停止、回放；左侧分为“记录复核”和“采集设置”。记录列表显示序号、来源与复核状态，选中后优先显示质量提示，再显示峰值、记录详情和拒绝原因。接受/拒绝/撤销以及应用设置始终位于面板底部；右侧显示力与响应波形。
- 频响与相干：左侧显示窗函数、基线选项、计算摘要和质量提示，计算按钮固定；右侧“频响与相干图”显示 H1 与相干，“谱数据”保留全部 SI 数据列及横向滚动。数据失效时返回图表标签和重新计算说明，避免停留在已禁用的数据标签。顶部按钮继续跳转到统一模态分析。
- 结构振型：左侧显示阶次、投影、带数值的幅度/速度滑块、连线编辑和结果说明；右侧为结构画布，播放与相位操作固定在画布下方。保持离页、手动相位及计算时暂停的原有行为。
- 图表采用统一的文字、边框和线条色；原形继续用灰虚线，变形用蓝实线。小窗口中的时域/频域曲线保留最小高度，通过图表区滚动查看，避免绘图区被压成细条。数值计算与单位没有变化。
- 实际截图发现工程替换后测量名称、结构连线起点可能为空白。修正集合刷新顺序：先通知新列表，再发布选中项，使 WPF 的选中对象和可见文字一致；新增工程重开回归，并在离屏流程检查连线端点的可见名称。

第二轮验证入口：

```powershell
dotnet artifacts/isolated-build/bin/OfflineValidation/debug/OfflineValidation.dll --ui-round2
```

产生 `artifacts/validation/ui-round2/` 下的 18 张真实 WPF 截图和 JSON 证据，覆盖 940×680、1200×820、144 DPI 位图、空状态、采集设置、记录复核、长文本、完整谱表、图表滚动与振型编辑。验证两条接受记录参与平均、一条拒绝记录被排除、谱失效后的标签切换、分析跳转、振型播放/手动相位/连线编辑/离页暂停；绑定错误为 0。第一轮 `--ui` 的完整流程也已复跑通过。

本轮 Debug 全量回归 590 项通过（Core 111、Storage 265、Numerics 64、Acquisition 47、Integration 103）；最终界面细化另复跑 Integration。正常 Debug/F5 构建 0 警告、0 错误。TRX 位于 `artifacts/test-results/ui-round2/`。本轮使用模拟敲击与解析模态样例，未连接硬件；离屏渲染不等同于实际显示器 DPI 切换或屏幕阅读器验收。

## 连续信号工作区

0.18.0 沿用工作台样式新增“信号采集”和“信号后处理”，导航保留旧页面索引并新增 9/10。采集固定开始/停止操作，独立显示数据源、实时已保存块和会话记录列表；后处理固定计算/取消，区分完整记录概览、所选原始时域、首段 FFT 和 Welch 频谱。统计/导出单独成页，参数区和图表区在小窗口中可滚动。

本轮查询 UI UX Pro Max 的 WPF `background progress cancellation`，采用后台计算、`IProgress<T>` 和取消令牌，实时预览约每 200 ms 更新一次。`--signals` 生成 9 张实际 WPF 截图、绑定错误为 0，并发现和修复紧凑窗口实时曲线高度不足的问题。验证范围与硬件边界见[连续信号验收](../requirements/continuous-signals.md)。

0.19.0 在分析参数侧栏加入可展开的“传感器灵敏度换算”，灵敏度数值和单位并排显示，结果单位单独选择，记录详情折叠以保留输入空间。使用 INotifyDataErrorInfo 显示就地错误，图表与导出单位取自已计算快照。单位下拉框使用枚举 SelectedValue 绑定，避免更换选项集合后内部选值存在但可见文字空白。`--signal-calibration` 验证字段错误、单位文字、双通道切换、旧方案兼容及 9 张实际截图。

0.24.0 新增“区段与对比”标签，保留既有标签索引。使用 UI UX Pro Max 的 WPF `data grid selection validation` 查询参考，沿用项目现有输入旁提示、原生表格/键盘选择及 Grid/DockPanel 布局。顶部保留集合打开/保存/导出，底部固定批量计算和取消，中间区域可滚动；统计表允许水平滚动，叠加图以颜色和线型共同区分最多四条曲线。编辑草稿、已保存区段和已算结果分别显示状态，更新动作显式失效缓存，参数不同不绘制可误读的叠加图。实际控件和小窗口验证见[区段验收](../requirements/signal-regions.md)。
