# NI USB-4431 接入记录

日期：2026-11-05；应用基线 0.7.0。用户已将 USB-4431 连接至开发主机，并确认目前仅连接采集卡 USB，尚未接力锤或响应传感器。本页区分本机检查结果、厂商能力和待实施工作。

## 首次只读检查

| 项目 | 实际结果 |
| --- | --- |
| 操作系统 | Windows 11 专业版，64 位，25H2，Build 26200 |
| 在场 USB 设备 | 枚举到 VID_3923 / PID_7317 |
| PnP 状态 | Error，ProblemCode 28 |
| 底层问题状态 | 0xC0000490，未找到兼容驱动 |
| 驱动绑定 | Provider、Version、INF、Service 均为空 |
| NI 软件 | 未检出 NI-DAQmx / NI MAX 安装项、相关服务及常规安装目录；System32/SysWOW64 中均未发现 nicaiu.dll |
| DAQmx 型号、序列号、设备名 | 驱动未就绪，尚不能查询；不能假设名称为 Dev1 |
| 采集、自检、标定 | 尚未进行 |

首次检查时型号来自用户提供，只能确认 USB 枚举，不能据此宣称 DAQmx 已识别产品或设备性能合格。微软对[代码 28 和 0xC0000490](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/cm-prob-failed-install)的定义与该次状态一致。首次检查未安装驱动、未创建采集任务、未启用 IEPE 或模拟输出。

## 安装后的检查（2026-11-05）

用户安装 NI-DAQmx 后重新连接设备，完成以下检查：

| 项目 | 实际结果 |
| --- | --- |
| NI-DAQmx | 26.8.0（2026 Q4），主包 26.8.0.49592-0+f440 |
| NI Package Manager / NI MAX | 26.8.1 / 26.8.0 |
| C 开发支持 | 已安装；系统目录存在 nicaiu.dll 26.8.0f440 |
| PnP 状态 | OK，ProblemCode 0；National Instruments 驱动已绑定 |
| 探针运行环境 | .NET 10.0.14，X64，通过 DAQmx C API 查询 |
| 设备 | Dev1，USB-4431，序列号 1ECFC79，非模拟设备 |
| 输入通道 | Dev1/ai0—Dev1/ai3 |
| 驱动返回能力 | 最低 1000 Hz，多通道最高 102400 Hz，支持同步采样 |
| 官方设备自检 | 14:48（北京时间），DAQmxSelfTestDevice 返回 0，无警告 |
| 真实输入采集 | 未进行；未启用 IEPE 或模拟输出 |

这些结果确认本机驱动、设备识别和自检可用，不代表输入信号、传感器标定或应用真实采集已验收。探针仅验证了版本查询、设备枚举、属性查询与自检，采集任务的 ABI、缓冲区和资源释放仍需单独验证。本机诊断原始记录保存在被 Git 忽略的 `artifacts/hardware/driver-check-2026-11-05.json` 和 `artifacts/hardware/device-self-test-2026-11-05.json`。

此后用户已断开采集卡；安装包与缓存按 [缓存迁移说明](ni-cache-migration.md)迁至 F 盘，已安装组件清单保持一致。

## 硬件与当前软件的差异

USB-4431 提供 4 路同步模拟输入、24 位 ADC，输入采样率范围 1—102.4 kS/s；输入支持 AC/DC 耦合。AI0—AI3 的 IEPE 可逐通道选择关闭或 2.1 mA。参数来源为 [NI 产品页](https://www.ni.com/en/shop/hardware/sound-and-vibration/model-usb-4431)与 [NI USB-443x 规格书](https://docs-be.ni.com/bundle/usb-443x-seri/raw/resource/enus/372485e.pdf)。

现有程序仅支持两通道模拟/回放，不能因为插入设备就自动实测。现有采样率模型是整数且上限 51200 Hz，真实适配需要保留驱动返回的实际采样率并正确生成时间/频率轴；不能静默取整或拿申请值替代实际值。硬件能力也不等同于现有应用已开放的范围。

## 接入顺序

1. 从 [NI 官方下载页](https://www.ni.com/en/support/downloads/drivers/download.ni-daq-mx.html)选择与 Windows 11、USB-4431 兼容的 NI-DAQmx，核对所选版本支持清单。准备 NI MAX 配置/诊断工具及 C 开发支持；下载登录由用户本人完成。安装结果、版本与重启需求另行记录。
2. 设备管理器不再报代码 28 后，在 NI MAX 核对产品型号、序列号和实际设备名，再执行自检。自检通过不替代输入通道测试。
3. 确认传感器型号、灵敏度及单位、所接 AI 通道、IEPE 需求、有无外置信号调理；明确之前不使用模拟器默认灵敏度作为实物标定。
4. 实现独立于界面的双通道原始电压采集，验证同步、实际采样率、超时、停止、拔线和重连。第一次先验证输入读取，不驱动 AO。
5. 将硬件来源、设备/通道、耦合、激励和实际采样率纳入不可变记录与工程格式，再接入预触发、敲击复核、H1/相干与工程保存。

上述步骤 1、2 中的驱动安装、设备查询和官方自检已完成；下一步实施双通道原始电压采集。传感器信息未确认前，先以 IEPE 关闭的电压输入验证读取与生命周期，接入实物并换算力/加速度之前再确认标定参数。

应用采用 .NET 10；NI 的既有 .NET Framework 支持不能直接当成 .NET 10 兼容性证明。本机已通过 x64 探针验证部分 NI-DAQmx C API，计划据此封装 Windows 适配层，继续验证采集接口与资源释放。设备枚举接口可参考 [NI 的文本编程设备查询说明](https://knowledge.ni.com/KnowledgeArticleDetails?id=kA00Z0000019P0rSAE)。供应商类型继续留在 Acquisition 层，不进入 Core。

## 待补充

- 力锤：型号、灵敏度（含单位）、供电/调理要求、连接通道。
- 响应传感器：型号、灵敏度（含 mV/g 或 mV/(m/s²) 的区别）、供电要求、连接通道。
- 目标最高分析频率、希望的频率分辨率、试件与敲击方式。

当前结论：驱动安装、设备识别与官方自检已通过，真实采集功能仍待开发与验收。
