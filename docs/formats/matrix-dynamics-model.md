# 耦合动力学模型包 v1

0.70.0 新增，schema=`modal-matrix-dynamics-v1`，独立于单条 FRF 的 `modal-dynamics-v1`。工程写入 v35；原始信号文件不变。ZIP 包含：

| 文件 | 内容 |
| --- | --- |
| model.json | 原始来源、正向自由度顺序、频段、算法、归一化、误差、复核、每阶参数、Phi 和残余矩阵 |
| parameters.csv / 模态参数.csv | 英文接口 / 中文表格；每阶一行 m/c/k 和有符号参与分量 |
| frf.csv / 频响矩阵.csv | 各频响组合全部原拟合频点的实测/拟合实虚部、幅值、相位和残差幅值 |
| reconstruct_matrix.py | Python 标准库重构、网格核对和模态/状态矩阵函数 |
| reconstruct_matrix_model.m | MATLAB 频响重构、网格核对和模态/状态矩阵函数 |
| README.txt | 单位、坐标与使用范围 |

CSV 为 UTF-8 BOM；小数与区域无关，空物理参数为空单元格、JSON null；零幅值相位为空。按列名读取，不依赖列序号。英文 CSV 的 phi_1…phi_d 对应 model.json.coordinates 的顺序；中文列标明自由度。显示/独立 CSV 的语言设置不影响 ZIP，总是提供中英文文件。

主要字段：

- `coordinates[]`：index 从 0 开始，point/axis/label 按规范化正向排列。H 第一维响应、第二维激励。原始有符号方向保存在 `sources[].response/excitation`，重构输出不要再次乘原始符号。
- `modes[]`：number、pole_key、frequency_hz、damping_ratio（比例，不是百分数）、reference_index/reference_dof、mass_kg、damping_n_s_per_m、stiffness_n_per_m、shape、static_vector_sqrt_m_per_n。
- `phi`：自由度×模态数，每列等于相应 mode.shape。`normalization=strongest-measured-dof-positive-v1`；每阶最强测量分量为 +1。该质量依赖参考测点/方向，不是称重质量。
- `residuals`：order=`row-major`；upper_m_per_n、lower_m_per_n_s2 为长度 d² 的实对称矩阵。单元 i,j 位于 i*d+j（从零计）。
- `review_status=fit-criteria-met/needs-review`、review_reasons、relative_error、cell_relative_errors、reciprocity_error、iterations、stop。通过仅指同批拟合条件；需复核仍能输出。
- `input_fingerprint`、sources、minimum_hz/maximum_hz：确定当前结果依据。导出不可另裁频段或切单位，曲线缩放不改变导出。

完整频响 `H_ij=sum(phi_ir*phi_jr/(m_r*s²+c_r*s+k_r))+U_ij+L_ij/s²`，s=j2πf。残余项每单元只加一次。所有响应为位移/力 m/N。

程序生成 `Mq/Cq/Kq=diag(m/c/k)`、`A=[0 I;-Mq\Kq -Mq\Cq]`、`B=[0;Mq\Phiᵀ]`、`C=[Phi 0]`、`D=0`。状态只含模态振子，残余项不在 A/B/C/D 中；不可用上述状态矩阵宣称全频拟合或省略铣削时滞。质量未确定的零贡献模态不能形成这套状态矩阵；频响重构可跳过该零贡献。

单独参数 CSV 是参数表，不包含完整残余矩阵。要在外部重建完整曲线，应使用模型包。任何绘图相位、幅值展示选择都不改变导出复数值。
