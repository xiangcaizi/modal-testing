# 数值验证工具

0.17.0：`OfflineValidation` 生成 `artifacts/validation/reports/` 的八类 PDF 与 PNG 图表包。使用带 pypdf、pdfplumber、Pillow 的 Python 运行 `check_report_files.py`，并确保 Poppler 的 `pdftoppm` 可用；该检查独立核对来源、参数、警告、页码、边界与图像尺寸，生成全部 PDF 页面的 PNG 和联系表。报告软件本身不依赖这些验证工具。

`generate_modal_fixtures.py` 使用 Python 标准库和独立的质量—弹簧—阻尼公式生成孤立无噪声、带噪声及相邻双模态 FRF，并写入真值和 SHA-256 清单。它不调用生产拟合器，固定随机种子为 20261104。

在仓库根目录执行 `python tools/validation/generate_modal_fixtures.py`。固定样例归档到 [data/fixtures/synthetic](../../data/fixtures/synthetic/README.md)。数值验证由 Numerics.Tests 完成；TRX 等报告写入忽略的 artifacts，不提交生成缓存。原始时域信号、谱分析和更完整的参数比较工具仍待后续扩展。
