# 自动验证

已建立四个 xUnit 测试项目：Core（FRF/模态参数单位、相位、约束和不可变性）、Storage（FRF/CMP 样例与异常）、Numerics（独立合成真值、频率/阻尼、质量提示和边界）、Integration（导入/拟合状态、四种图表叠加、残差、频段、参数/系数选择、取消与失败）。基础拟合阶段共 109 项：Core 23、Storage 57、Numerics 15、Integration 14。运行 `dotnet test ModalTesting.sln` 或 VS Code“项目: 测试”。

Integration 当前为 Windows 下的 ViewModel 集成验证，不操作真实设备或文件对话框。Acquisition 的目录仍是待实施范围，尚无相应测试项目。

固定样本位于 data/fixtures。合成真值、外部参考和真实测量分别标记来源；硬件测试须显式启动。
