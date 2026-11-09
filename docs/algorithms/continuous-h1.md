# 连续信号 Welch H1

算法标识 `continuous-welch-h1-v1`，转换标识 `continuous-accelerance-to-receptance-v1`。实现位于 Core/Signals/SignalTransfer.cs 与 Numerics/Signals/SignalTransferAnalyzer.cs。

对同一原始记录的一个力参考 x 及多个加速度响应 y，按相同样本区间、分段长度 N、重叠与窗函数分段。各通道原始电压先按分析方案换算为 SI；加速度即使显示单位选 g，也按标准重力 9.80665 转到 m/s²。可选每段去均值，窗为矩形或周期 Hann。

采用未归一化前向 FFT，平均自/互谱密度：

- Gxx = mean(conj(X) X) × c / (fs × sum(w²))
- Gyy = mean(conj(Y) Y) × c / (fs × sum(w²))
- Gxy = mean(conj(X) Y) × c / (fs × sum(w²))
- H1 = Gxy / Gxx，单位 m/s²/N
- γ² = |Gxy|² / (Gxx Gyy)，数值微小越界钳位到 [0,1]

单边系数 c 在 DC/Nyquist 为 1，其他频点为 2。互谱方向保留响应相位，符合 [SciPy CSD 的共轭约定](https://docs.scipy.org/doc/scipy/reference/generated/scipy.signal.csd.html)。H1 的自谱/互谱比值定义可参见 [NI 分析手册](https://docs-be.ni.com/bundle/370192c/raw/resource/enus/370192c.pdf)。

先平均谱再求比值；相干仅在至少两段、力谱有效且响应谱大于零时提供。重叠段有统计相关性，显示平均段数但不宣称独立试验数。Gxx 不超过选区力谱峰值的 1e-8（功率 −80 dB）或为零时，H1/相干均为空。此相对门限不代表硬件噪声标定。绝对电压达到量程 99.9% 标为疑似过载，保留预览但禁止作为模态输入。

模态桥接仅接受至少 12 个连续有效正频率点，逐点 Hdisplacement = −Hacceleration / (2πf)²。不得跨缺口插值或补零。每个响应成为独立测量项，共享同一原始记录身份；沿用原有复数最小二乘拟合算法，不新增自动选阶。

按 16384 点块读取所选通道；分段和谱累加内存与记录时长无关。参考 FFT 每段计算一次，多个响应复用。FFT 点数沿用 256—65536 的 2 次幂，重叠 0/50/75%，一次最多 20 万个响应谱点。末尾不足完整分段的样本不参与谱平均，单独报告尾部点数。

每条结果的 `SampleFingerprint` 为此次选区中该力参考/该响应两个通道按样本交错、IEEE754 小端编码的 SHA-256，包括未参与谱平均的尾部。同时增加其他响应不改变这一对的身份。谱指纹再覆盖算法、完整记录/配置快照、选区、通道索引、换算、质量计数及自/互谱。它用于来源一致性检查，不是针对恶意修改者的签名；归档仍执行原始文件独立 SHA-256 校验。

自动验证使用解析多正弦经过已知单/双模态传递函数的时域数据检查复数 H1、SI 换算、符号、拟合频率/阻尼和保存重开；另用逐点直接 DFT 独立核对非周期含噪选区的 Hann、自/互谱、端点及三种重叠率。上述为软件数值验证，不代表硬件实测精度。
