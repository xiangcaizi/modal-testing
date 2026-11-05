# F5 构建恢复与验证隔离

日期：2026-11-05，应用版本保持 0.12.0。

## 问题与发现

F5 报 `CS2001`，缺少 `obj/Debug/net10.0-windows/Views/CmpUnitSelectionWindow.g.cs`。对应 XAML 和后台源码完整；这是 WPF 编译生成文件。

接手检查时该生成文件已存在，普通 Debug 编译成功，未再次重现原始失败。发现此前仅设置 `OutputPath` 的验证共用正常 `obj/Debug`，Desktop 生成文件清单同时记录 JointValidation、AssistantValidation 和 ExportValidation 三套输出。这是需要消除的缓存混用风险；现有证据不足以确认原始失败瞬间是否还有并行构建。

## 处理

- VS Code“项目: 测试”采用 `--artifacts-path artifacts/isolated-build`，同时隔离输出、生成文件和还原缓存。
- 增加“项目: 重建 Debug”，保留 F5 原有程序路径；开发文档停用仅修改 `OutputPath` 的做法。
- 完成 Debug 重建，并将 Desktop 的旧 `obj/Debug/net10.0-windows` 缓存移入 `artifacts/build-diagnostics/desktop-debug-cache-before-reset/` 留存，再用正常编译重新生成。原始 XAML 和业务代码未修改。

## 验证结果

- 隔离 Debug 测试：457 项通过，0 失败、0 跳过（Core 77、Storage 209、Numerics 57、Acquisition 47、Integration 67）。报告位于 `artifacts/test-results/build-isolation/`。
- 对普通构建的 1,175 个文件比对时间戳和 SHA-256，隔离测试后无变化，记录位于 `artifacts/build-diagnostics/isolation-check.json`。
- Debug 重建、直接执行 VS Code 预启动编译配置、移出旧 WPF 缓存后的正常编译均为 0 警告、0 错误；缺失的 `.g.cs` 已重新生成。
- 本次验证覆盖 F5 的预启动编译，没有重新操作 VS Code 的调试按钮或断点。
