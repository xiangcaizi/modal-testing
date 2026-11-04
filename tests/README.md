# 自动验证

已建立三个 xUnit 测试项目：Core（FRF/模态参数单位、相位、约束和不可变性）、Storage（FRF/CMP 样例与异常）、Integration（导入状态、四种图表数据、频段、参数/系数选择、取消与失败）。CMP 阶段共 89 项：Core 23、Storage 57、Integration 9。运行 `dotnet test ModalTesting.sln` 或 VS Code“项目: 测试”。

Integration 当前为 Windows 下的 ViewModel 集成验证，不操作真实设备或文件对话框。Numerics、Acquisition 的目录仍是待实施范围，尚无相应测试项目。

固定样本位于 data/fixtures。合成真值、外部参考和真实测量分别标记来源；硬件测试须显式启动。
