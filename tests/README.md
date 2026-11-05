# 自动验证

已建立四个 xUnit 测试项目：Core（单位、数据约束和工程关联）、Storage（FRF/CMP 解析、工程往返和写入保护）、Numerics（独立合成真值、频率/阻尼、质量提示和边界）、Integration（导入/拟合/工程状态、图表、频段、参数选择、取消与失败）。工程阶段共 139 项：Core 25、Storage 80、Numerics 15、Integration 19。运行 `dotnet test ModalTesting.sln` 或 VS Code“项目: 测试”。

Integration 当前为 Windows 下的 ViewModel 集成验证，不操作真实设备或文件对话框。Acquisition 的目录仍是待实施范围，尚无相应测试项目。

固定样本位于 data/fixtures。合成真值、外部参考和真实测量分别标记来源；硬件测试须显式启动。
