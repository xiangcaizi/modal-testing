# Numerics 验证范围

已建立 xUnit 项目，目前 15 项用例验证孤立模态拟合：独立质量—弹簧真值族、Python 固定样例及噪声、带符号系数、非等间距和极端幅值尺度、相邻模态/稀疏/窄频段提示、异常输入、相位约定、取消和结果不可变性。

HMC 局部频段仅验证运行和数值有限，不用 CMP 作为正确答案。详见[算法规格](../../docs/algorithms/isolated-mode-fitting.md)与[验收记录](../../docs/requirements/isolated-mode-fitting.md)。谱平均、相干、时域到 FRF 以及振型测试仍待实现。
