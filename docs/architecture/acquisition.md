# 双通道原始采集与回放

采集架构始于 0.6.0；0.7.0 增加与谱分析的衔接。

## 模块和不可变数据

Core 的 `AcquisitionSettings` 保存采样率、整段长度、预触发长度、正向力阈值及两个 `ChannelSettings`。通道含名称、测点、方向、物理量、V/SI 灵敏度和 ±V 量程；当前限定一个力输入、一个加速度响应。方向只作溯源标记，未执行坐标变换。输入电压限制在声明量程内，达到端点为过载提示。

`IAcquisitionSource` 提供固定设置、来源、说明和可取消的异步 `SampleBlock` 流；每次枚举从样本 0 开始。块内两路同步、有限数值，长度 1—4096，包含绝对起始样本序号。Acquisition 实现模拟及已保存记录回放，只引用 Core；回放输入由 Desktop 从 Storage 恢复后的 Core 模型提供。

`ImpactRecord` 防御性复制完整原始电压，保留 GUID、UTC 完成时间、来源、当时设置、原始流内起始序号。触发序号 = 起始序号 + 预触发长度。SI 值随读取按各自灵敏度计算；不存第二套可互相矛盾的换算数组。`ImpactEntry` 另存待复核/接受/拒绝及拒绝原因；复核更换包装对象，不修改记录。`AcquisitionSession` 保存下一次使用的已应用设置和记录列表，限制 100 条、合计 100 万点。

## 触发和运行状态

`ImpactRecorder` 检查块序号连续，使用固定长度队列保留预触发样本。在队列已满且上一力值 < 阈值、当前力值 >= 阈值时触发；负脉冲和开始时持续高电平不构成有效触发。取队列加触发点及后续点，恰好达到记录长度才返回。样本空缺、重复、乱序、越量程、未触发结束或触发后提前结束均失败，不返回部分数据。

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Armed: 开始 / 回放
    Review --> Armed: 再次开始 / 回放
    Stopped --> Armed: 再次开始
    Faulted --> Armed: 修正后开始
    Armed --> Recording: 正向越阈值且预触发已满
    Recording --> Review: 达到完整点数
    Armed --> Stopped: 取消
    Recording --> Stopped: 取消
    Armed --> Faulted: 结束或无效数据
    Recording --> Faulted: 结束或无效数据
```

Desktop 在后台任务执行接收和分段，通过 UI 上下文报告状态。共享忙碌状态阻止工程切换、导入、保存和复核；取消后等待源释放，不添加不完整记录。进度报告带操作代号，旧任务的排队通知不能覆盖下一次操作。原始数组不可变，保存快照和复核相互独立。表格更换列表时屏蔽 WPF 清空选择的中间回写，保留同一记录的选择。

回放以当前选中记录的原始电压、原始采样率和原始阈值重新分块，重新检测触发并比较完整样本。它不使用当前编辑框的新设置；不将回放复制品加入敲击集合，避免未来平均重复计数。停止或失败保留原集合和曲线。

## 模拟与质量提示的定义

`simulated-impact-v1` 为确定性数据源，无随机噪声：主力脉冲是约 4 ms 的半正弦、标称峰值 100 N，在预触发缓冲填满后约 0.25 s 开始。连击在 30 ms 后增加 0.75 倍脉冲；过载脉冲峰值为力通道满量程的 1.5 倍；无敲击的力与响应均为零。电压按通道灵敏度生成，再裁剪到声明量程。

响应来自质量 2 kg、固有频率 120 Hz、阻尼比 0.02 的单自由度模型：`m*x'' + c*x' + k*x = F`，`k=m*(2πfn)^2`、`c=2ζm*2πfn`。每个样本区间内力恒定，使用解析状态转移更新位移/速度，记录区间起点的加速度。独立测试检查首次非零输入的 `a=F/m`、自由衰减峰值间隔和对数减量；不依赖本软件拟合器验证自身。

软件按块延时近似播放，Windows 调度会延长墙钟时间；这不是实时采样时钟。采样时间始终由样本序号和声明采样率决定。当前没有抗混叠滤波、传感器噪声/漂移、模拟前端或 ADC 量化模型，不能用来认证实际设备带宽和精度。

质量提示算法直接读取未加窗的力和响应：任一路 `abs(V) >= range` 提示疑似削顶；触发后力降到 0.2 倍阈值以下，再达到阈值且距首次触发至少 3 ms，提示疑似连击。这是已明确阈值的早期启发式，不评估噪声、衰减充分性、激励频带或复杂反弹，且不会自动拒绝记录。用户可以人工复核并保存原因。

厂商资料说明了敲击触发/预触发设置与连击复核的实际需求：[SVIBS 锤击设置](https://www.svibs.com/resources/ARTeMIS_Modal_Help/DAQ_Hammer_Setup_Dlg.html)、[Endevco 连击影响](https://www.endevco.com/our-resources/ask-the-experts/modal-testing-double-impact)。本阶段的具体阈值与模型是本项目自己的可测试定义，未宣称复现厂商内部算法。异步流与取消约定参考 [Microsoft 异步流说明](https://learn.microsoft.com/en-us/dotnet/csharp/asynchronous-programming/generate-consume-asynchronous-stream)。

0.7.0 已增加窗函数、自/互谱及平均、H1 FRF 和多次记录相干；测量组兼容条件、输入指纹与拒绝/撤销后的结果失效规则见[频谱算法规格](../algorithms/impact-spectra.md)。加速度/力不能直接作为位移/力传入当前拟合器。

0.8.0 新增独立的 `IVoltageDeviceProvider` / `IVoltageStream`，供未标定的 USB-4431 电压接入使用，不复用含默认灵敏度的敲击设置。`VoltageStreamInfo` 保存请求与实际采样率，`VoltageRecord` 保存完整电压；NI 句柄与原生类型留在 Acquisition。见[生命周期、离线测试与实机验收说明](../hardware/voltage-acquisition.md)。
