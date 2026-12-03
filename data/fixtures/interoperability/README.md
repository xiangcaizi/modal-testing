# 自建格式互操作样例

本目录的 4 份 FRF、6 份 CMP 完全由本项目独立生成，采用 GPL-3.0-only；不包含原参考软件的数据，也不代表实测信号。生成器不读取第三方文件：

```powershell
python tools/validation/generate_interoperability_fixtures.py
```

`manifest.json` 给出计算公式、参数、单位、点数与 SHA-256 校验值。FRF 由独立质量—弹簧—阻尼方程叠加；CMP 明确写出选定参数，覆盖公英制、负传递参数、缺失质量/刚度和多测点格式。

- `three-mode-*`：1280、640、2300 Hz 三个模态，CMP 刻意保留非升序频率，检查导入不重排；FRF 为 0—5000 Hz、1 Hz 间隔。
- `unit-*`：公英制成对数据，FRF 为 0—899 Hz；换算使用精确的英寸、磅力与磅质量定义。
- `cross-metric.cmp`：带符号传递参数，不能直接解释为结构总质量。
- `single-legacy.cmp`、`multi-point-legacy.cmp`：未声明单位；后者为六阶、两点、不含质量/刚度，第二点坐标输入 25 mm。

这些数据用于解析和单位转换回归，不作为真实测量准确度的证据。真实格式兼容仍以用户实际文件及导入校验为准。
