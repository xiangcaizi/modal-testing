动力学模型包 · modal-dynamics-v1

中文查看：打开“模态参数.csv”和“频响曲线.csv”。列名、方向和状态为中文，数值与英文表一致。
程序读取：parameters.csv、frf.csv、model.json 的英文接口保持兼容，附带示例继续读取这些文件。
质量列为空时请看“质量参数说明”：复数精修并不自动成为实模态质量—阻尼—刚度模型。
实模态表明确区分“归一化质量”和“测点等效质量”，不得把归一化 m=1 kg 当作测得的质量。

实模态结果（result_origin=real-modal）
  parameters.csv 直接给出频率、阻尼比、质量 m、阻尼系数 c、刚度 k、输入/响应参与系数。
  必须读取 normalization 或 model.json 的 real_modal.basis：
    TransferUnitMass：传递频响，m=1 kg 是归一化约定，不是由这条数据测得的真实模态质量。
    DrivingPoint：用户声明同点同向条件下得到的测点等效 m/c/k。
  每个模态满足 m*qdd + c*qd + k*q = input_gain*F；总响应 x = sum(response_gain*q) 加残余响应。
  尤其是跨点传递频响，不能丢掉参与系数后把 m/c/k 直接当作刀尖自频响参数。
  Python 可调用 response_at_mck；MATLAB reconstruct_model 会自动使用 m/c/k 和参与系数，并与极点模型核对。
  反向参考力作为 input_gain=-1 保存；模型重构始终与原始记录的方向约定一致。
  零贡献且无法确定等效质量的模态保持 null/空值，参与重构的贡献为零并标记需复核。

先查看 model.json 的 result_origin（原识别/复数精修/实模态）、review_status、review_reason 和测点方向。
导出不改变工程的采用状态；needs-review 表示仍需复核，eligible-for-adoption 也不等于独立物理验证。

文件
  parameters.csv：每行一个模态，频率 Hz，阻尼比无量纲（0.02 = 2%）。
    原识别/复数精修包含极点与留数；实模态包含 m/c/k、参与系数与归一化方式。两者均保留来源、测点方向和拟合频段。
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

原识别/复数精修的直接换算（非实模态拟合）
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
