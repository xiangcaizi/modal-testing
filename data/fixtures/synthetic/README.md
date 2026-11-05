# 合成真值

这些是由独立公式生成的位移/力频域数据，不是实物采集数据。生成器为 [generate_modal_fixtures.py](../../../tools/validation/generate_modal_fixtures.py)，仅使用 Python 标准库，不调用本项目的 C# 拟合器。

| 文件 | 真值与用途 |
| --- | --- |
| isolated-mode-clean.frf | fn=503.25 Hz、阻尼比 0.02、质量 2 kg，背景 `(2e-9 − i1e-9)` m/N；无噪声 |
| isolated-mode-noisy.frf | 同上，实部和虚部分别加入高斯噪声，标准差为理想响应峰值幅值的 0.002；随机种子 20261104 |
| overlapping-modes.frf | 叠加 480 Hz / 0.02 / 2 kg 与 520 Hz / 0.018 / 2.5 kg 两个模态；检查单模态失配提示 |

全部使用 350—650 Hz、步长 0.5 Hz、601 点和 m/N 单位。单模态公式为 `1/(k − mω² + i cω)`，其中 `k=m(2πfn)²`、`c=2ζm(2πfn)`。完整参数、生成约定和 SHA-256 在 [manifest.json](manifest.json)。

在仓库根目录运行 `python tools/validation/generate_modal_fixtures.py` 可重新生成这三份固定数据及清单。验收容差和结果见[基础拟合验收](../../../docs/requirements/isolated-mode-fitting.md)。

不要把本项目拟合器的输出直接复制为其自身正确答案。

0.10.0 增加 `joint-close.frf`（498/506 Hz）、`joint-noisy.frf`（480/520 Hz，独立高斯噪声）、`joint-four.frf`（400/460/525/590 Hz，交替正负响应方向）。同为 350—650 Hz、0.5 Hz 步长、601 点。独立生成器为 [generate_joint_fixtures.py](../../../tools/validation/generate_joint_fixtures.py)，完整真值和校验见 [joint-manifest.json](joint-manifest.json)。运行该生成器只更新这三份数据与专属清单；原有三份样例保持不变。验证见[联合拟合验收](../../../docs/requirements/joint-modal-fitting.md)。
