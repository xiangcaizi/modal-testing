动力学模型包 · modal-dynamics-v1

先查看 model.json 的 result_origin（原识别/本次精修）、review_status、review_reason 和测点方向。
导出不改变工程的采用状态；needs-review 表示仍需复核，eligible-for-adoption 也不等于独立物理验证。

文件
  parameters.csv：每行一个模态。频率 Hz，阻尼比无量纲（0.02 = 2%），留数 m/(N*s)。
  frf.csv：同一频率网格的实测/模型实虚部、幅值、相位和复数残差，位移/力单位 m/N。
  model.json：完整模型、频段、测点、方向、来源、质量状态和原因。
  reconstruct.py：Python 标准库读取与重构示例；无需安装数值库。
  reconstruct_model.m：MATLAB 读取与重构示例。

Python：解压后运行 python reconstruct.py；或导入 load_model(folder)、response_at(model, frequency_hz)。
MATLAB：进入解压目录运行 reconstruct_model；也可 [H,model,fHz] = reconstruct_model(pwd)。
示例会核对重构与 frf.csv 是否一致；这个核对只验证导出数据，不是物理模型核验。

模型定义（s = +j*2*pi*f，f 以 Hz 输入）
  H(s) = sum_r [ R_r/(s-p_r) + conj(R_r)/(s-conj(p_r)) ] + U + L/s^2
  p = -zeta*omega_n + j*omega_n*sqrt(1-zeta^2), omega_n = 2*pi*f_n
  U 为高频残余项，m/N；L 为低频残余项，m/(N*s^2)。二者每个模型只有一份。
  parameters.csv 中 model_upper/model_lower 列按行重复，不能再按模态累加。
  加速度/力频响 = s^2 * H(s)。不要把本包的位移/力再次当作加速度积分。
  模型仅在 minimum_hz 至 maximum_hz 内拟合；残余项不能直接当作有限带宽之外的完整时域结构模型。

质量、刚度和阻尼系数
  只有记录为同点同向、留数实部可忽略（|Re(R)| <= 1e-8*|Im(R)|）、模态系数为正时才换算。
  alpha = -2*omega_d*Im(R), m_eff = 1/alpha, k_eff = m_eff*omega_n^2, c_eff = 2*zeta*omega_n*m_eff。
  它们是该测点/方向归一化的等效参数，不是结构实际质量；不包含 U、L 的贡献。
  其余情况 CSV 留空、JSON 为 null；空值绝不是零。完整复数模型始终保留。
  physical_parameter_status：
    available：满足上述代数与测点条件，不代表质量复核通过。
    point-or-direction-not-driving-point：测点/方向未知、不同点、不同向或坐标冲突。
    complex-mode：复数模态不能直接等同于实质量—阻尼—刚度振子。
    nonpositive-modal-coefficient：模态系数非正。
    outside-numerical-range：换算超出数值范围。
  任意复数留数仍可写成二阶传递项：
    [2*Re(R)*s + 2*(zeta*omega_n*Re(R)-omega_d*Im(R))] / [s^2+2*zeta*omega_n*s+omega_n^2]。

铣削程序接入
  本包对应一条“响应方向/激励方向”频响，不会自动生成整个频响矩阵。
  Z 向敲击 + XYZ 响应对应 Hxz、Hyz、Hzz，不能当成 Hxx、Hyy、Hzz。
  不同频响项需统一测点、方向、正负号和单位后组装矩阵；切削力系数、刀具几何和切削参数另行输入。
  不把相位信息丢弃后用于稳定性计算；未通过复核的模型可试算，但保留其状态和原因。
