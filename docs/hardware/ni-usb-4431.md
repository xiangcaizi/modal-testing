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

型号来自用户提供；当前只能确认 USB 枚举，不能据此宣称 DAQmx 已识别产品或设备性能合格。微软对[代码 28 和 0xC0000490](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/cm-prob-failed-install)的定义与本机状态一致。首次检查未安装驱动、未创建采集任务、未启用 IEPE 或模拟输出。

## 硬件与当前软件的差异

USB-4431 提供 4 路同步模拟输入、24 位 ADC，输入采样率范围 1—102.4 kS/s；输入支持 AC/DC 耦合。AI0—AI3 的 IEPE 可逐通道选择关闭或 2.1 mA。参数来源为 [NI 产品页](https://www.ni.com/en/shop/hardware/sound-and-vibration/model-usb-4431)与 [NI USB-443x 规格书](https://docs-be.ni.com/bundle/usb-443x-seri/raw/resource/enus/372485e.pdf)。

现有程序仅支持两通道模拟/回放，不能因为插入设备就自动实测。现有采样率模型是整数且上限 51200 Hz，真实适配需要保留驱动返回的实际采样率并正确生成时间/频率轴；不能静默取整或拿申请值替代实际值。硬件能力也不等同于现有应用已开放的范围。

## 接入顺序

1. 从 [NI 官方下载页](https://www.ni.com/en/support/downloads/drivers/download.ni-daq-mx.html)选择与 Windows 11、USB-4431 兼容的 NI-DAQmx，核对所选版本支持清单。准备 NI MAX 配置/诊断工具及 C 开发支持；下载登录由用户本人完成。安装结果、版本与重启需求另行记录。
2. 设备管理器不再报代码 28 后，在 NI MAX 核对产品型号、序列号和实际设备名，再执行自检。自检通过不替代输入通道测试。
3. 确认传感器型号、灵敏度及单位、所接 AI 通道、IEPE 需求、有无外置信号调理；明确之前不使用模拟器默认灵敏度作为实物标定。
4. 实现独立于界面的双通道原始电压采集，验证同步、实际采样率、超时、停止、拔线和重连。第一次先验证输入读取，不驱动 AO。
5. 将硬件来源、设备/通道、耦合、激励和实际采样率纳入不可变记录与工程格式，再接入预触发、敲击复核、H1/相干与工程保存。

应用采用 .NET 10；NI 的既有 .NET Framework 支持不能直接当成 .NET 10 兼容性证明。初步考虑通过 NI-DAQmx C API 封装 Windows 适配层，取得驱动后再验证 ABI、库位数和资源释放。设备枚举接口可参考 [NI 的文本编程设备查询说明](https://knowledge.ni.com/KnowledgeArticleDetails?id=kA00Z0000019P0rSAE)。供应商类型继续留在 Acquisition 层，不进入 Core。

## 待补充

- 力锤：型号、灵敏度（含单位）、供电/调理要求、连接通道。
- 响应传感器：型号、灵敏度（含 mV/g 或 mV/(m/s²) 的区别）、供电要求、连接通道。
- 目标最高分析频率、希望的频率分辨率、试件与敲击方式。

当前结论：USB 已枚举，驱动缺失；下一步是完成驱动环境和设备自检，不是宣称真实采集功能已经完成。
