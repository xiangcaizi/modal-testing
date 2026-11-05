# Desktop

WPF 主窗口、采集页、分析页、工程树、图表和振型显示。启动时装配设备、计算与存储服务。

当前已实现主窗口、导航、FRF/CMP 导入与缺失单位对话框、四种曲线、频段选择、频响数据表、参考模态参数和逐阶测点系数；支持局部孤立模态拟合、叠加曲线、残差、质量提示和取消，以及工程新建/打开/保存/另存为、未保存提醒。导入/拟合/工程状态位于 ViewModels，视图位于 Views；MainWindow 处理文件/单位窗口、离开前保存提示和应用生命周期。

后续按需增加 Views、ViewModels、Controls、Resources、Bootstrap。数值计算放在 Numerics，文件读写放在 Storage。

Desktop 依赖 OxyPlot.Wpf 2.2.0。格式解析由 Storage 完成，原始单位与 SI 值由 Core 管理；ViewModel 不修改已导入的原始数组。

0.6.0 的 AcquisitionView 与 ViewModel 采集分部实现模拟配置、触发状态、敲击列表、人工复核、时域双图与工程记录回放。异步任务使用共享忙碌保护和取消；复核列表保持当前选择，回放不重复加入记录。0.7.0 加入谱平均、H1 与相干。

0.8.0 的 VoltageAcquisitionView 支持 USB-4431 刷新、双通道原始电压采集、停止、波形和实际采样率显示，完整记录随工程保存；实机验收待完成。设备服务可注入离线替身，默认构造不查询或启动设备。传感器标定接入和多模态拟合仍待实现。

0.9.0 的 SpectraView 增加局部模态拟合，相关状态集中在 `MainWindowViewModel.SpectralFitting.cs`：频段、转换、异步拟合/取消、叠加曲线、残差和来源。结果独立于导入 FRF，谱输入变化时失效，随工程版本 5 保存重开。

0.10.0 新增 MultiModeView 和 `MainWindowViewModel.MultiMode.cs`，管理人工初值的 2—4 阶联合拟合。只有对应来源变化才失效，新增工程版本 6 往返；已有两种单模态结果继续保留。

0.11.0 新增“自动推荐并拟合”和“检查当前结果稳定性”，显示四次扰动指标及失败原因。自动操作完成后一次性提交，取消/失败保留旧结果；可选择双模态时域模拟，工程格式升级为 7。

0.12.0 新增 ExportView 与 `MainWindowViewModel.Export.cs`，管理当前来源、内容、格式、单位和导出频段；MainWindow.Export 处理系统保存对话框。导出按当前快照写入，取消/失败不修改工程或目标旧文件。MainWindow 支持注入 ViewModel，离屏验证与路由命令使用同一实例。

0.13.0 用 ModalAnalysisView 与 MainWindowViewModel.Analysis 统一来源、频段、拟合方式、曲线和导出跳转。原单模态/联合算法及工程结果结构保留，旧 FrfAnalysisView 和 MultiModeView 移除，SpectraView 仅提供谱计算与跳转。当前结果按来源/方法过滤；输入预览与已提交结果使用不同图模型，编辑草稿不改写已有结果。

0.14.0 新增 MainWindowViewModel.Measurements 和 MeasurementSetupView；顶部选择测量项，概要编辑编号/方向/坐标。保存前冻结当前项，切换恢复其数据与会话草稿；忙碌期间禁止切换。新 FRF 不覆盖已有项，CMP/原始硬件电压保持工程公共内容。
