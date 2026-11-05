# Desktop

WPF 主窗口、采集页、分析页、工程树、图表和振型显示。启动时装配设备、计算与存储服务。

当前已实现主窗口、导航、FRF/CMP 导入与缺失单位对话框、四种曲线、频段选择、频响数据表、参考模态参数和逐阶测点系数；支持局部孤立模态拟合、叠加曲线、残差、质量提示和取消，以及工程新建/打开/保存/另存为、未保存提醒。导入/拟合/工程状态位于 ViewModels，视图位于 Views；MainWindow 处理文件/单位窗口、离开前保存提示和应用生命周期。真实采集和多模态拟合尚未实现。

后续按需增加 Views、ViewModels、Controls、Resources、Bootstrap。数值计算放在 Numerics，文件读写放在 Storage。

Desktop 依赖 OxyPlot.Wpf 2.2.0。格式解析由 Storage 完成，原始单位与 SI 值由 Core 管理；ViewModel 不修改已导入的原始数组。

0.6.0 的 AcquisitionView 与 ViewModel 采集分部实现模拟配置、触发状态、敲击列表、人工复核、时域双图与工程记录回放。异步任务使用共享忙碌保护和取消；复核列表保持当前选择，回放不重复加入记录。尚未计算采集 FRF/相干。
