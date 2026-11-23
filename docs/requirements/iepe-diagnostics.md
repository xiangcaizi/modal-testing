# IEPE 硬件线路诊断（0.62.0）

## 问题与范围

此前软件只回读输入量程、AC/DC、激励来源与设置电流；用户能看到 2.1 mA 配置，却无法得知加速度计线路是否开路。0.62 在现有 USB-4431 适配器接入硬件故障标志，同时提供独立线路检查和连续记录保护。工程仍为 v31、信号仍为 MTSIG004；未添加仿真产品接口或自动设备复位。

## 驱动语义

- 开路：`DAQmxGetReadOpenCurrentLoopChansExist`，为真时再读取 `DAQmxGetReadOpenCurrentLoopChans`。
- 短路：`DAQmxGetReadOvercurrentChansExist`，为真时再读取 `DAQmxGetReadOvercurrentChans`。
- Exists 读取会清除硬件锁存状态，并缓存通道列表；每轮只读一次，再取对应列表。C `bool32` 绑定为 `uint`。
- 故障返回的是虚拟通道，通过 `DAQmxGetPhysicalChanName` 定位物理输入，再按工程逻辑顺序显示。不因倒序或非连续 AI 编号标错传感器。
- IEPE 全关时不调用这些查询。开启的输入在每次 Read 后检查；不支持、缺少入口、空/异源故障列表等不能解释为无故障。
- 快照保留检测时间和最近读取块的结束位置，位置不是故障起始点。开路/短路无异常也不证明灵敏度、安装或测量准确性。

NI 官方依据：[IEPE 检测接口](https://knowledge.ni.com/KnowledgeArticleDetails?id=kA00Z0000019VINSA2)、[USB-443x 规格第 5 页](https://docs-be.ni.com/bundle/usb-443x-seri/raw/resource/enus/372485e.pdf)、[关闭 IEPE 的要求](https://knowledge.ni.com/KnowledgeArticleDetails?id=kA03q000000kPGTCA2)。本机 NI-DAQmx ANSI C 头文件核对了签名和读取缓存顺序。

## 行为

“检查 IEPE 线路”使用当前通道设置，等待 5 秒、读取一个数据块并查询状态，结束关闭供电；支持取消与 15 秒期限。不写入信号文件。诊断结果以文字明确区分待检测、未启用、无故障标志、开路、短路及未知，保留通道和时间；修改设置后失效。

连续采集故障时不发布可疑读取块，停止并关闭 IEPE。已有写盘前缀与中断原因保留，零样本也有可读结束记录。线路故障留在采集页；正常停止仍进入后处理。清理失败仍显示关闭未确认信息，不被原始故障覆盖。

## 验证

新增自动测试覆盖查询顺序、虚拟/物理映射、乱序和混合 IEPE、开短路同时报告、未知状态、检查取消、断电清理错误、第一块和后续块故障、文件重开、旧配置测试回归及 WPF 绑定。离线界面验证入口为 `--iepe-diagnostics-ui`，覆盖 1200×820 和 940×680、详情展开、正常/故障/取消状态。

2026-11-23 Release 全量回归通过 1,371 项（Core 208、Acquisition 101、Storage 393、Numerics 296、Integration 373），零失败、零跳过。结果位于 `artifacts/test-results/20261123-iepe-diagnostics/final/`。界面验证通过，零绑定错误，截图与报告位于 `artifacts/validation/iepe-diagnostics/20261123-094621/`；紧凑窗口中诊断详情可滚动，未选择记录文件时隐藏空的位置/容量区域。

实机检测仅通过显式 `--iepe-hardware-check <已保存实测记录>` 启用，要求确认采集停止且接线仍匹配记录。设备型号、名称及序列号必须匹配，才按保存的通道设置检查；不做设备复位、AO 输出或自动重试。

## 2026-11-23 实机观察

用户确认已停止采集，力锤 AI0、加速度计 AI2。17:41:30（Asia/Shanghai）在 USB-4431 / Dev1 / 1ECFC79 上以 AC、2.1 mA、4096 Hz 检查：AI0 未报告开路/短路，AI2 报告开路；两个故障查询都成功，虚拟到物理映射成功。故障在首个 27 样本读取块被发现，未写信号文件。结束没有 Stop、关闭 IEPE 回读或 Clear 错误。

证据：`artifacts/hardware/iepe-diagnostics/20261123-094130.json`。这是一次线路状态检查，不能定位到线缆某一段或证明传感器本体损坏；没有故意短接或拔线做故障注入。全部故障分支通过离线驱动替身验证。
