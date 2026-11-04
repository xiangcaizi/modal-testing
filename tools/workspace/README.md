# 工作区工具

check_environment.py 列出 Git、VS Code、Python，并在工作区中查询由 global.json 选择的 SDK。PATH 尚未更新时会尝试 Windows 标准安装位置。缺失 SDK、SDK 版本不满足要求、缺失 Git 或非 Windows 环境时返回失败。

可从 VS Code 运行任务菜单调用，或执行 `python -X utf8 tools/workspace/check_environment.py`。这不替代应用构建和 GUI 验证；Python 仅供辅助脚本使用，运行 WPF 应用不依赖 Python。
