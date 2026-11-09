# 数值验证工具

0.25.0 使用 `--signal-bands` 验证频段均方值/RMS/占比/参考变化、参考标签、PSD 缓存复用、无效/无频点/窄频段、零参考、集合重开复算、参数同步与独立图表快照。输出 `artifacts/validation/signal-bands/report.json` 与 14 张实际 WPF 离屏截图，覆盖 1200×820、940×680 主窗口及 900×600 图表内容。使用独立合成数据和隔离工作区，不访问 NI 或真实用户草稿；既有 `--signal-regions` 也按新视图布局复跑。见[频段验收](../../docs/requirements/signal-bands.md)。

0.24.0 使用 `--signal-regions` 验证命名区段添加与选择、RMS/PSD 解析比值、缓存和取消、统计/频谱比较、集合保存重开/定位、多窗口保护和不同记录通道选值。输出 `artifacts/validation/signal-regions/report.json` 与 9 张实际 WPF 截图，含 940×680 布局；另复用或生成约 236 MB 的一小时合成记录，比较四个分散的 2 秒区段。它不是一小时实时采集测试，不接入 NI，也不访问真实用户工作区。

0.23.0 使用 `--signal-capture` 验证保存位置、容量预警/受控停止、探测失败、滚动波形和结束状态，输出 `artifacts/validation/signal-capture/` 下报告与 10 张截图；另有一分钟最高采样率演示源实时节拍写盘和内存观察。见[采集保障验收](../../docs/requirements/signal-capture-health.md)。

0.22.0 使用 `--signal-readings` 验证原始电压质量摘要和定位、谱峰值表绑定、固定游标/差值、键盘输入按钮、940×680 布局及第二实例保护。输出 `artifacts/validation/signal-readings/report.json` 和 9 张实际 WPF 截图，使用隔离工作区与合成数据。

0.21.0 工作区验证使用 `--signal-workspace`，输出至 `artifacts/validation/signal-workspace/`。在隔离目录创建合成记录和工作区，实际 WPF 验证备注绑定、重启恢复、缺失文件、拒绝错误记录、定位后恢复草稿、计算前保存方案及复算，生成 7 张截图和报告；不读写真实用户工作区或操作硬件。

0.20.0 后处理工作台验证使用 `--signal-inspection`，输出至 `artifacts/validation/signal-inspection/`。验证轴事件触发细节读取、实际样本值、选区和计算前预览、错误状态、缩放不改变频谱、读取/计算/导出进度以及取消保留已有输出。复用或生成一小时样本规模的合成记录，记录本机耗时与验证进程峰值工作集，并输出 11 张实际 WPF 截图和 JSON；不操作用户窗口或硬件。

0.19.0 灵敏度换算验证使用 `--signal-calibration`，输出至 `artifacts/validation/signal-calibration/`。用解析电压信号自动验证 N、g、m/s²、PSD 平方缩放、双通道配置、字段错误、下拉框可见标签、v2 方案复算与 v1 电压兼容，以及原文件哈希不变。生成 9 张实际 WPF 截图和带真值核对的 JSON。该流程不接入物理传感器。

0.18.0 连续信号验证使用 `--signals`，结果位于 `artifacts/validation/signals/`。覆盖显式演示录制、手动停止、真实 WPF 绑定、时间段分析、方案复算、CSV 导出、原文件哈希不变和截断尾部恢复。另加速生成一小时/4096 Hz 的双通道解析样本（约 236 MB），检查末段随机读取、完整 Welch 平均及有界绘图。它不是一小时实机耐久测试。截图覆盖 940×680 与 1200×820。

界面检查：构建 `OfflineValidation` 后，运行 `dotnet artifacts/isolated-build/bin/OfflineValidation/debug/OfflineValidation.dll --ui`。该模式离屏渲染真实 WPF 控件，检查所有页面导航、分析来源切换、单/联合拟合、测量切换和保存重开，并记录绑定错误。截图及 JSON 位于 `artifacts/validation/ui-workbench/`，详见[工作台界面](../../docs/architecture/ui-workbench.md)。

第二轮界面检查使用 `--ui-round2`，输出至 `artifacts/validation/ui-round2/`。覆盖采集记录选择与接受/拒绝、谱平均排除拒绝记录、谱数据失效返回提示、模态分析跳转、工程切换后的可见测量名称、振型播放/相位/连线编辑和离页暂停。18 张实际 WPF 截图包含空状态、940×680 / 1200×820、小窗口图表滚动、采集设置与谱数据标签，以及 144 DPI 位图。

0.17.0：`OfflineValidation` 生成 `artifacts/validation/reports/` 的八类 PDF 与 PNG 图表包。使用带 pypdf、pdfplumber、Pillow 的 Python 运行 `check_report_files.py`，并确保 Poppler 的 `pdftoppm` 可用；该检查独立核对来源、参数、警告、页码、边界与图像尺寸，生成全部 PDF 页面的 PNG 和联系表。报告软件本身不依赖这些验证工具。

`generate_modal_fixtures.py` 使用 Python 标准库和独立的质量—弹簧—阻尼公式生成孤立无噪声、带噪声及相邻双模态 FRF，并写入真值和 SHA-256 清单。它不调用生产拟合器，固定随机种子为 20261104。

在仓库根目录执行 `python tools/validation/generate_modal_fixtures.py`。固定样例归档到 [data/fixtures/synthetic](../../data/fixtures/synthetic/README.md)。数值验证由 Numerics.Tests 完成；TRX 等报告写入忽略的 artifacts，不提交生成缓存。原始时域信号、谱分析和更完整的参数比较工具仍待后续扩展。
