# Numerics

负责信号预处理、谱与平均、FRF、相干、敲击质量判断、模态拟合、重构与振型数值计算。只依赖 Core 的模型和合同。

算法应可脱离界面运行；其定义、单位、假设和校验方法维护在 docs/algorithms。

0.10.0 实现 `JointModeFitter` 的 2—4 阶联合拟合；0.11.0 新增 `ModalCandidateFinder` 和 `JointFitAssistant`，以幅值候选初始化，并执行四次初值/频段扰动。见[自动分析规格](../../docs/algorithms/automatic-modal-analysis.md)。振型和完整自动选阶待完成。

当前 `ModalFitting/IsolatedModeFitter` 实现位移/力 FRF 的局部孤立模态复数最小二乘，返回频率、阻尼、带符号柔度系数、背景、重构、残差及质量提示，支持异步取消。无第三方运行时包；范围和公式见[算法规格](../../docs/algorithms/isolated-mode-fitting.md)。0.7.0 增加 Spectra/ImpactSpectrumAnalyzer 与 FFT，支持谱平均 H1/相干，见[算法规格](../../docs/algorithms/impact-spectra.md)。振型能力仍待实现。
