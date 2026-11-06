# 结构振型阶段验收（0.16.0）

日期：2026-11-06。范围为显式测量节点连线、同轴相对实振型显示/动画、几何持久化和自动验证。

| 检查 | 验证结果 |
| --- | --- |
| 几何约束 | 自连接、空 ID、孤立引用、正反重复、空边、缺坐标、重合坐标及超范围坐标均拒绝 |
| 变形公式 | X/Y/Z 三轴、负方向修正、相反相位、零幅度、周期性、点序变化及投影数值验证通过 |
| 数据归属 | 缺少共同结果的端点只显示原形；旧输入与旧几何不能冒充有效场景 |
| 保存 | v10 保留 ID 连线和共同结果，重开各相位帧一致；v9 不生成连线，历史 v1—8 迁移继续回归 |
| 编辑 | 无效修改保留原几何/保存状态；有效坐标修改使共同结果失效但保留几何；独立拟合及连线增删保持各自职责 |
| 动画 | 实际 STA WPF 控件绑定与定时器推进；帧更新保留图表对象，不改变工程保存状态；拖动相位、切页、换阶、保存、卸载和结果清除均暂停 |
| 离线证据 | 实际页面渲染、工程保存重开、四相位坐标独立 Python 核对、原有导出文件回归 |

测试记录位于 `artifacts/test-results/structure/`。离线验证工具沿用 `tools/validation/OfflineValidation`，生成：

- `artifacts/validation/structure/five-point-animation.mtproj`
- `artifacts/validation/structure/report.json`
- `artifacts/validation/structure/phase-0.png`、`phase-90.png`、`phase-180.png`、`phase-270.png`
- `artifacts/validation/structure/structure-xz.png`、`structure-compact.png`、`structure-editor.png`

示例沿用独立解析五点共同拟合输入，不调用显示函数产生真值。第二阶相对分量为 `[.8, 1, .2, -1, -.9]`，连接节点跨度 0.8 m，显示幅度 15%。独立检查按 `z_i=.8×.15×shape_i×cos(phase)` 对照实际帧，误差阈值 1e-8 m，并核对 X/Y、连线 ID、模态指纹及 0/90/180/270° 四相位。画面检查覆盖 1200×1000、940×680，等轴测与 XZ 视图以及连线编辑。

该验证不等于实际位移标定、有限元模型验证或硬件验收。现阶段没有多轴完整振型、自动补点/支承、表面网格、自由三维旋转或动画文件导出。后续可优先补充分析结果报告与可追溯的图表输出，真实设备到位后独立验证电压采样、传感器标定和实物敲击。

最终 Debug/Release 各 **575/575** 通过：Core 111、Storage 256、Numerics 64、Acquisition 47、Integration 97；记录位于 `artifacts/test-results/structure/`，独立汇总为 `summary.json`。普通 Debug/F5 预启动构建 0 警告、0 错误，锁定依赖还原通过。独立读取验证保留 29 个导出文件及 3609 个空 H1 行，并新增四相位几何核对。离屏渲染/STA 测试不宣称完成文件对话框或 F5 断点操作。
