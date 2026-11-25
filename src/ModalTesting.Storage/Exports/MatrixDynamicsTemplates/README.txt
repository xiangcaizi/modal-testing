耦合实模态动力学模型

model.json 是完整程序接口，parameters.csv 和 frf.csv 为英文程序数据；模态参数.csv、频响矩阵.csv 为中文阅读表。
坐标顺序见 model.json.coordinates。响应是矩阵行，激励是矩阵列，均已转换为声明坐标的正轴和 SI 位移/力 m/N。

每阶按该阶静态向量绝对值最大的测量自由度归一为 +1。mass_kg 是该参考自由度的模态等效质量，不是结构称重质量。
必须保留 shape/Phi 和 reference_index。各阶参考自由度可以不同，不能将跨通道单独拟合的质量混用。
阻尼比 0.02 表示 2%；频率为 Hz；阻尼系数 N·s/m，刚度 N/m。

Mq*qdd + Cq*qd + Kq*q = Phi^T*F
x = Phi*q
Mq/Cq/Kq 是模态坐标的对角矩阵，Phi 是 自由度数×模态数。
它们不是物理坐标质量矩阵；每个模态都参加总位移和切削力反馈。

Python：python reconstruct_matrix.py
或导入 load_model、response_at、modal_system。modal_system 返回保留模态的 Mq,Cq,Kq,Phi,A,B,C,D。
MATLAB：[H, model, fHz, system] = reconstruct_matrix_model(pwd)
H(response,input,frequency)，system 提供上述矩阵；均无需控制工具箱。

脚本在导出频率网格核对参数重构与已保存拟合曲线是否一致。此核对不是独立物理验收，也不表示模型满足铣削工况。
review_status / review_reasons 保留拟合复核结果，需复核结果允许导出。

上下残余矩阵 upper + lower/s^2 只在拟合频段内用于频响重构，每个组合仅加一次。
状态空间 A/B/C/D 只包含保留的振子，不包含频带残余项。不能将残余项直接解释为全频时域模型或直接外推。
若残余响应对目标铣削频段有明显影响，应扩大建模频段/补充模态，或在频域计算中保留完整频响。
示例不计算切削力或颤振稳定图；自编程序仍需刀具几何、切削参数、切削力系数和时滞。
