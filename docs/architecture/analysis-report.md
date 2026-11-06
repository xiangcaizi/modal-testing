# 分析报告的快照、绘图与写入

0.17.0 在已有结果导出的有效性约束上构建报告，工程格式保持 10。

`Storage.Exports.AnalysisReport` 保存一个来源范围内的不可变工程副本、报告 ID、版本、时间、项目保存状态、元数据、质量提示、参数表和数值图表。参数和指纹复用 `ResultExport` 规则；曲线直接来自对应的不可变结果，避免重新拟合、补零或从当前绘图对象抓取缩放范围。所选范围不包含无关测量项和独立电压记录。

`MainWindowViewModel.PrepareReportAsync` 在 UI 线程捕获工程和选择，再在后台整理模型。它沿用全局忙碌与取消入口，保留工程路径和脏标记。报告预览为模态窗口，导出使用生成时的快照；窗口关闭后释放快照，不在主 ViewModel 缓存过期报告。

`Desktop.Reporting.ReportFigures` 建立独立 OxyPlot 模型，输出 1600 × 900 PNG。图中保留来源类别、报告 ID、输入指纹。无效 H1/相干使用 Undefined 点打断线；结构图通过 `StructureModeScene` 计算，固定等轴测、相位 0°、15% 显示幅度。缺少几何或端点不在共同结果中时记录说明，不偷偷缩减连接。

`ReportRenderer` 在专用后台 STA 线程上执行字体、OxyPlot 和 WPF 绘制。分页布局只计算一次，绘图指令分别作用于 PDFsharp 和 WPF 预览，图片流保留到渲染结束。正文使用 Windows SimHei 字体，科学符号回退到 Arial，并嵌入 PDF；图表保留高分辨率图像。长文字按实际字体宽度换行，表格跨页重复表头，页脚带报告 ID 和页数。最多 256 页，超限显式失败，不截断结果。

新增 PDFsharp-WPF 6.2.4，并锁定依赖；其官方包声明 MIT，参见 [NuGet 包](https://www.nuget.org/packages/PDFsharp-WPF/6.2.4) 和 [官方构建说明](https://docs.pdfsharp.net/General/Overview/Choose-PDFsharp-version.html)。运行时不依赖 Python、浏览器、Office 或系统打印机。校验工具使用 Python / Poppler 独立读取和渲染，属于开发环境。

`PreparedReport` 保存生成好的 PDF、预览 PNG 和图表 PNG。ZIP 的清单使用 `modal-analysis-report-v1`；包含报告标识、来源指纹、元数据、质量提示、参数表、图名及结构显示约定，不包含原始时域样本。PDF 与图表包不是工程文件，不能重新导入为可编辑工程。

文件输出上限 128 MiB；先写入同目录临时文件、刷新到磁盘，取消检查通过后替换。扩展名、覆盖意愿或写入失败不破坏已有文件，提交后不再因迟到取消而宣称原文件保持不变。预览窗口独立管理写入状态，禁用重复导出并在关闭时请求取消。
