# 辅助工具

workspace 用于开发环境检查；reference 用于资料来源和提取；validation 用于合成与结果比较；packaging 用于未来安装包生成。

工具产生的报告和安装文件写入 artifacts，产品运行算法放在 src。

[OfflineValidation](validation/OfflineValidation/Program.cs) 自动运行双/四模态与含噪声样例、双模态时域到拟合、保存重开和实际 WPF 控件离屏渲染。从项目根目录运行 `dotnet run --project tools/validation/OfflineValidation --configuration Release`。产物位于 `artifacts/validation/assistant/`，不访问真实硬件或操作用户窗口。
