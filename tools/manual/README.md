# 图解操作手册与可操作案例

适用版本：0.78.3，工程格式 v41。截图由当前代码重新运行实际 WPF 流程生成；不要只替换版本号。

输出位于 `artifacts/user-manual/0.78.3-release/`，最终资料包包含：

- 48 页中文 PDF（A3 横向，优先屏幕阅读）和可离线打开、放大截图的 HTML。
- 44 幅带编号框选的当前 WPF 页面图。
- 双频信号 `.mtsignal`、三次四通道敲击 `.mtsignal`、已准备 H1 的起始工程。
- 后处理、单条模态、单参考实模态、双参考实模态四个完成工程及中文模态参数、时域与频谱 CSV。
- 工程所需的 `.data` 文件夹、参考值、验证记录与文件校验。

## 生成

在仓库根目录执行。专用输出目录用于生成，脚本会更新其中同名练习和参考文件；人工练习应复制到其他目录。

```powershell
dotnet build tools/validation/OfflineValidation/OfflineValidation.csproj --artifacts-path artifacts/manual-build
dotnet artifacts/manual-build/bin/OfflineValidation/debug/OfflineValidation.dll --user-manual
```

使用已配置的文档 Python 环境（ReportLab、Pillow、pdfplumber），运行：

```powershell
python tools/manual/build_guide.py
python tools/manual/verify_guide.py
```

字体采用 Windows 自带微软雅黑，PDF 嵌入使用到的字形。HTML 无外部脚本、字体、CDN 或网络资源。浏览器验证使用隔离的无界面 Chrome：

```powershell
node tools/manual/check_html.cjs <playwright-package-path>
```

所有 PDF 页面需用 Poppler 渲染后目视复核，包括中文标题和正文的两种字重；`verify_guide.py` 另外检查每页文本和字符边界。文字检查不能替代页面目视复核。

## 数据与截图来源

`OfflineValidation/UserManualAssets.cs` 生成解析教学数据，通过正式 `.mtsignal` 写入器、桌面 ViewModel、H1 及模态算法完成流程。使用实际 WPF 控件离屏截图，不连接真实设备、不操作用户窗口、不使用剪贴板或实测文件。通道设置与硬件采集页面为未在线采集的界面示意，手册明确说明。

双频加速度为 `0.3 + 2 sin(2π50t) + sin(2π120t)`，单位 m/s²；另一电压通道前 8 秒只有 80 Hz，后 4 秒叠加 180 Hz。采样率 2048 Hz，共 12 秒。分析 0～8 秒、4096 点 Hann、50% 重叠时，FFT 两峰为 2、1 m/s²，Welch 平均 7 次。

敲击记录总长 22 秒，4/10/16 秒有三个不同幅值的短半正弦力脉冲。响应由 8192 点离散频率模型生成，两个模态为 60/150 Hz、阻尼 0.02/0.03。位移/力模型各方向贡献分别为 X `[0.25,-0.12]`、Y `[-0.18,0.22]`、Z `[0.8,0.35]`，乘以 `s²` 后施加力谱并逆变换为加速度。使用离散解析模型是为了得到可复现的教学结果，不声称模拟真实泄漏、环境干扰或设备精度。

原始通道始终以电压保存。练习使用力锤 10 mV/N、加速度 10 mV/(m/s²) 的教学标定，并保留 `Simulation` 来源。没有重新引入软件仿真采集接口。

## 验证范围

生成器验证双峰幅值、三次合格敲击、三响应 H1、单条 LSCF 与实模态、共同极点重构/实模态、2×2 多参考 pLSCF/耦合实模态、保存重开、原始数据校验和零硬件调用。另将全部六个工程及 `.data` 复制到新目录，以实际桌面数据模型逐个打开原始记录，要求解析后的记录路径位于新目录，验证资料包可搬移。

文档检查覆盖 48 页、所有本地链接、参考数值、PDF 中文与文本边界、ZIP 完整性与文件校验。浏览器检查覆盖目录跳转、截图弹窗、原尺寸、Esc 关闭及窄屏不横向溢出。最终还应目视核对每幅框选与步骤一致。

维护时同时修改 `guide_content.py` 与实际操作截图状态；不要仅替换文字中的版本号。若修改了窗口布局，重新采集控件坐标并逐页检查标注。

双参考练习由 `UserManualMatrix.cs` 完成：两个原始文件分别为 X/Y 力参考，都有 X/Y 响应，形成完整 2×2 FRF。两阶真实 m 为 2/4 kg，f 为 60/150 Hz，ζ 为 0.02/0.03，形状为 (1,0.4)、(-0.5,1)。原始记录、两组 H1、起始与完成工程一并提供。

0.78.2 补充实际实振型页面 `26d-common-real-shapes` 和 `36b-matrix-shapes`，以及两份全部模态振型 CSV。验证逐行检查测点、参考和 φ 与当前结果相同；主参数表仍含同一组振型分量。全部截图按新版重新生成。

0.78.3 更新三个稳定图入口的选入／取消、同链换点、表格查看与选入区别，以及多参考重复组的整组选取说明。练习调用各模块正式点选入口，实际页面截图全部重新生成，保存／重开及导出校验保持。
