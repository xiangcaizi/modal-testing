# MTSIGNAL v1 / v2 / v3 / v4

独立的电压文件，扩展名 `.mtsignal`，用于连续记录。与工程 JSON 分开存储，不受其 64 MiB 文件限制。0.31 起工程保存会复制原文件到同名 `.data` 文件夹，通过相对路径和完整文件 SHA-256 关联；原始编码及只读规则不变。所有数值字段使用 little-endian；文件仅支持顺序追加，完成后只读打开。0.30.0 新绑定或非两通道记录写入 v3；旧式两通道仍可写 v1/v2，全部继续读取。

## 布局

| 部分 | 字节 / 内容 |
| --- | --- |
| 魔数 | 8 字节 ASCII `MTSIG001`、`MTSIG002`、`MTSIG003` 或 `MTSIG004` |
| 记录头长度 | Int32，2—65536 |
| 记录头 | UTF-8 JSON；camelCase；枚举为字符串；禁止未知字段 |
| 记录头摘要 | SHA-256，32 字节，对 JSON 原始字节计算 |
| 数据帧 | 重复出现的 DATA 帧，见下表 |
| 结束帧 | ASCII `END!` + Int32 JSON 长度 + UTF-8 JSON |

记录头保存 GUID、UTC 开始时间、Hardware/Simulation 来源、设备与序列号、请求和实际采样率、两个通道的名称/物理标识/单位/耦合/量程/激励。v1/v2 均限定 V、±10 V、IEPE 0、AC 或 DC、两个不同通道，采样率 1000—102400 Hz。v2 扩展元数据，不改变 DATA 帧布局，也不代表支持可变通道。

## v2 采集配置快照

`configuration` 必须非空，含 `setup` 和 `routes`。`setup` 包含配置 `id`、`revision` 和逻辑通道列表 `channels`。各通道有 `id/name/point/direction/role/sensor`；sensor 为空或缺省表示电压直通。非空 sensor 包含 `sensorId/componentId/name/model/serialNumber/component/calibrationRevision/calibration`；型号和序列号可为空，其他必填字段不能缺失。calibration 的四个字段与下述方案换算一致，但传感器不能标为 Voltage。

`routes` 各项含 `channelId` 和 `physicalChannel`，必须恰好覆盖记录中的两个物理输入，禁止重复逻辑通道、物理输入或传感器分量。读取按物理标识和稳定 ID 关联，不用配置列表位置猜测标定。记录头禁止重复字段、未知字段、缺少必填参数、无效身份和灵敏度。摘要保护整个记录头，包括快照。

v1 不能携带非空 configuration；v2 缺少 configuration 拒绝读取。库写入不带配置的旧式 SignalHeader 时仍生成 v1，桌面新采集始终传入快照。0.28.0 及更早程序不支持 v2。旧记录按电压读取，不补造传感器身份；已有分析草稿和显式加载的方案仍优先于采集默认值。

| DATA 帧字段 | 字节 |
| --- | --- |
| ASCII `DATA` | 4 |
| 每通道样本数 | Int32，1—4096 |
| 首样本序号 | Int64，从 0 开始，必须连续 |
| 样本负载 SHA-256 | 32 |
| 交错 Float64 负载 | 每个采样时刻按头部 channels 顺序写入全部电压；N 个采样时刻 × C 个通道 × 8 字节；v1/v2 的 C 固定为 2 |

结束 JSON 长度上限 32768 字节；字段为 sampleCount、finishedUtc、completion、message。结束状态为 Stopped（主动停止）、SourceEnded（有限来源结束）、Interrupted（异常）；message 最多 4096 字符，JSON 转义后的字节长度仍可容纳完整中文消息。读取核对样本数、状态和时间，拒绝结束帧后的额外数据。结束信息自身无摘要，头和样本有摘要。

缺少结束信息或末帧不完整时，仅恢复此前完整、连续且校验通过的数据，标为 Interrupted；恢复时间不能当作真实结束时间。完整块序号错误、未知帧类型、摘要错误或非有限样本会导致拒绝读取，不跳过中间坏块。

## v3 可变通道

头部 `channels` 为有序的 1—64 项，唯一物理标识决定负载列；`configuration` 必填，路由必须覆盖全部输入。配置通道新增可选 `inputChannel`，非空时须与该通道 ID 的实际 route 完全一致，禁止重复输入。重排 setup 本身不会改变 route 的身份对应；样本列始终以头部 channels 为准。

v3 仍限定 V、±10 V、IEPE 0、AC/DC 和 1000—102400 Hz，这是 v3 格式范围，不代表任意设备支持。头部仍最多 64 KiB，全部元数据须在该限额内。读块长度使用 C 计算，缺尾只恢复完整块；错位/哈希错误/非有限值拒绝读取。v1/v2 拒绝非两通道或非空 inputChannel。无绑定的旧式双通道库调用仍写 v1/v2，其余新配置写 v3。0.29.0 及更早版不能读 v3。

## 有界读取和写入

采集读取与文件写入通过容量 32 的块队列连接。队列满显式中止。主动停止取消后续读取，并排空已接收块；不承诺保存尚在硬件缓冲区中的数据。写入每约一秒请求刷盘，结束时再次刷盘；异常断电可恢复范围仍受操作系统和硬盘实际持久化影响。

打开时顺序扫描文件进行校验，每 256 帧建立一个稀疏定位项。概览最多保留 2048 个极值区间，绘图最多 4096 点；分段分析每次读取最多 65536 样本，FFT 最多 65536 点，时域结果最多 3000 点。整个记录不会装入内存；稀疏索引仍随文件帧数缓慢增长。文件句柄保持只读、拒绝外部写入共享。

功率谱使用 `PSD × fs × sum(w²) / sum(w)²`；PSD 为分段单边 `factor × |FFT|² / (fs × sum(w²))` 的算术平均，DC/Nyquist 的 factor 为 1，其余为 2。FFT 幅值为首段 `factor × |FFT| / sum(w)`。公式口径参考 [SciPy Welch 官方说明](https://docs.scipy.org/doc/scipy/reference/generated/scipy.signal.welch.html)，实现使用项目内 FourierTransform，不依赖 Python。

## 分析方案 v1 / v2 / v3

独立 JSON，format 为 `modal-testing-signal-analysis`，version 为 1。保存 recordingFile（相对方案目录）、recordingId、recordingSamples、actualRateHz、completion 和 options。options 含 channel、startSample、sampleCount、segmentLength、overlapPercent、window、removeMean。

0.19.0 写入 version 2，在 options 中增加必填的 calibrations 对象：channel1、channel2 各有 kind、sensitivity、sensitivityUnit、outputUnit。两个通道都必须存在且参数有效，即使只分析其中一个。示例：

```json
"calibrations": {
  "channel1": { "kind": "Force", "sensitivity": 10, "sensitivityUnit": "MillivoltsPerNewton", "outputUnit": "Newton" },
  "channel2": { "kind": "Acceleration", "sensitivity": 100, "sensitivityUnit": "MillivoltsPerG", "outputUnit": "G" }
}
```

电压直通使用 Voltage / 1 / None / Volt。灵敏度单位还支持 VoltsPerNewton、VoltsPerG、MillivoltsPerAcceleration、VoltsPerAcceleration，后两者的加速度单位是 m/s²。加速度结果可用 MetresPerSecondSquared 或 G；力结果只用 Newton。拒绝维度不匹配、非正或非有限灵敏度，以及换算系数平方发生溢出或下溢的参数。

读取方案 v1 时没有 calibrations，按两个电压直通通道处理；v1 不能夹带 v2 换算设置。方案 v2 缺少设置会报错，不推测默认灵敏度。两通道再次保存方案写 v2；非两通道使用下述 v3。方案版本与原始 MTSIGNAL 文件版本独立；后处理不添加或改写原始文件中的样本或快照。

数值计算先以 `x = voltage × scale` 换算原始样本，再计算时域、统计和频谱；谱功率自然带有 scale²。导出频谱与统计记录当前通道的换算参数、物理量单位和非实物标定声明。时域 CSV 保留旧的 value_V 列，并追加 converted_value、converted_unit、sensor_kind、sensitivity、sensitivity_unit、scale_per_V；原电压仍可独立核对。

0.30.0 对非两通道写方案 v3：`options.calibrations` 使用 `channels: [标定对象, ...]`，不含 `channel1/channel2`；数组顺序与记录头 channels 一致。每项结构沿用 v2，数量必须与原始记录一致，选中下标必须在范围内。v3 必须含数组，不能混用旧字段；v1/v2 禁止夹带数组。两通道默认仍写 v2。读取及套用方案先核对数量、身份与范围，全部成功才替换当前记录。原始文件版本与方案版本独立。

重新打开核对记录 GUID、总样本数、实际采样率和结束状态，之后恢复参数，由用户再次计算。身份检查和 SHA-256 用于误操作/损坏检查，不构成防恶意篡改的数字签名。方案与 CSV 输出使用同目录临时文件完成后替换，失败时保留原输出。


## v4 输入调理与 IEPE

0.35.0 起，头部存在非零激励或 `configuration.setup.channels[].input` 时写入 MTSIG004；必须保存 configuration。input 包含 coupling 与 excitationAmps，属于逻辑通道；头部 channels 保存驱动回读核对后的实际设置。硬件来源两者须一致，演示来源的实际激励必须为 0。元数据接受 0—20 mA 的有限电流；非零电流要求 AC，实际可用值在开始采集时由适配器限制，当前 USB-4431 为 0 或 2.1 mA。v1—v3 拒绝非零激励或新 input 字段；无新增设置时继续沿用原来的版本选择规则。原始 Float64 帧及摘要规则不变。

启用 IEPE 后软件在启动采样时钟前等待 5 秒，不产生这段等待的样本，也不丢弃已采样的数据。startedUtc 仍表示本次记录创建时间，样本相对时间从第一个采样点计起。
