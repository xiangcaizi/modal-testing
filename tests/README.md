# 自动验证

已建立五个 xUnit 测试项目：Core（单位、数据约束和工程关联）、Storage（FRF/CMP 解析、工程往返、版本兼容和写入保护）、Numerics（独立合成真值、频率/阻尼与质量提示）、Acquisition（模拟、触发、连续性、取消与回放）、Integration（导入/拟合/采集/工程流程、图表、窗口加载与表格绑定）。0.6.0 共 197 项：Core 38、Storage 97、Numerics 15、Acquisition 20、Integration 27。运行 `dotnet test ModalTesting.sln` 或 VS Code“项目: 测试”。

Integration 为 Windows 下的 ViewModel 和 WPF 控件验证，不操作真实设备或原生文件对话框。实际窗口检查单独记录于[采集验收](../docs/requirements/simulated-acquisition.md)。Acquisition 测试不需要硬件或 WPF。

固定样本位于 data/fixtures。合成真值、外部参考和真实测量分别标记来源；硬件测试须显式启动。
