# 辅助工具

`OfflineValidation --signal-capture` 验证连续采集空间保护、界面状态和 102400 Hz 双通道演示源的一分钟实时节拍录制，输出位于 `artifacts/validation/signal-capture/`。独立工作区和容量替身用于异常注入，不调用 NI、不填满真实磁盘；压力阶段使用实际磁盘容量查询。见[验收记录](../docs/requirements/signal-capture-health.md)。

workspace 用于开发环境检查；reference 用于资料来源和提取；validation 用于合成与结果比较；packaging 已提供 Windows x64 自带运行时的免安装包构建与解压自检，见[交付工具](packaging/README.md)。

0.26.0 的 `OfflineValidation --signal-soak` 运行 30 分钟真实时间、102400 Hz 双通道写盘，检查文件增长、内存、滚动预览和停止后的完整读取；短运行可用 `--soak-seconds 10`。证据单独保存在 `artifacts/validation/signal-soak/`，测试不调用 NI。运行中的工具所用输出目录不要同时重建；发布脚本使用独立的 `artifacts/package-build/`。

工具产生的报告和安装文件写入 artifacts，产品运行算法放在 src。

[OfflineValidation](validation/OfflineValidation/Program.cs) 自动运行双/四模态与含噪声样例、双模态时域到拟合、保存重开和实际 WPF 控件离屏渲染。从项目根目录运行 `dotnet run --project tools/validation/OfflineValidation --configuration Release`。产物位于 `artifacts/validation/assistant/`，不访问真实硬件或操作用户窗口。

0.12.0 同时生成四组拟合 FRF、曲线/比较/参数/检查 CSV 和时域 H1 CSV。随后运行 `python tools/validation/check_export_files.py`，由 [Python 标准库检查器](validation/check_export_files.py) 独立验证 21 个文件、空值及数值一致性，输出 `exports-check.json` 和 SHA-256 清单。
