# 数值验证工具

`generate_modal_fixtures.py` 使用 Python 标准库和独立的质量—弹簧—阻尼公式生成孤立无噪声、带噪声及相邻双模态 FRF，并写入真值和 SHA-256 清单。它不调用生产拟合器，固定随机种子为 20261104。

在仓库根目录执行 `python tools/validation/generate_modal_fixtures.py`。固定样例归档到 [data/fixtures/synthetic](../../data/fixtures/synthetic/README.md)。数值验证由 Numerics.Tests 完成；TRX 等报告写入忽略的 artifacts，不提交生成缓存。原始时域信号、谱分析和更完整的参数比较工具仍待后续扩展。
