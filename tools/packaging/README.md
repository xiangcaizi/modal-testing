# 构建与交付工具

0.26.0 提供 Windows x64 自带运行时的免安装文件夹和 ZIP；默认只构建已提交源码，并在启动自检和解压复测通过后交付到 `artifacts/packages`。不修改系统、驱动或用户工作区。

发布脚本需要 PowerShell 7.2 及以上，在仓库根目录运行。

VS Code 可选择“终端 → 运行任务 → 项目: 发布免安装包”，或运行：

```powershell
pwsh -NoProfile -File tools/packaging/Publish-Portable.ps1
```

开发候选包可显式使用 `-Suffix candidate1 -AllowDirty`；已有输出拒绝覆盖，使用不同后缀继续构建。仅在主动更新依赖时使用 `-UpdateLockFiles`，检查并提交 `locks/` 变化后再做正式发布。正常发布以 `--locked-mode` 使用独立的 win-x64 锁文件，不修改开发用的 `packages.lock.json`。

发布采用 Release、win-x64、self-contained、未裁剪、非单文件；运行时版本固定在 `runtime-version.txt`，本版为 10.0.14。后续升级运行时或应用版本时需同步检查发布锁文件并重新验证。官方依据：[dotnet publish](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-publish)与 [NuGet 锁文件](https://learn.microsoft.com/en-us/nuget/consume-packages/package-references-in-project-files#locking-dependencies)。

每次构建使用新暂存目录，附带使用说明、信号处理文档、依赖许可、版本/源码提交/依赖清单与逐文件 SHA-256。压缩后解压到含中文和空格的新路径再次检查，再移动到最终目录。ZIP 校验值为相邻的 `.zip.sha256`；检查报告为 `.validation.json`。正式包要求 `SourceDirty=false`。生成文件和数 GB 的耐久记录均不提交 Git。

`Test-Portable.ps1` 先校验全部文件及自包含运行配置，再直接运行包中的 exe。子进程使用空的 `DOTNET_ROOT`、只含 Windows 系统目录的 PATH 和不同工作目录，并核对实际加载的 CLR/WPF/OxyPlot/PDFsharp 路径全部位于包内。程序的显式开发参数 `--verify-package <新的绝对路径>` 使用隔离工作区及禁止 NI 调用的替身，完成约 4 秒演示录制、手动停止、频段真值、集合复算、CSV、PNG 和 PDF 依赖渲染；校验结束再次确认包文件未改变。此模式不显示或操作用户已有窗口，不读取其本机草稿。

第三方 OxyPlot 许可取自对应提交 `74d1600e66199bbf8630c79929e1d0fa46e4101d`，PDFsharp 取自 `v6.2.4`；源地址分别为 [OxyPlot LICENSE](https://github.com/oxyplot/oxyplot/blob/74d1600e66199bbf8630c79929e1d0fa46e4101d/LICENSE) 和 [PDFsharp LICENSE](https://github.com/empira/PDFsharp/blob/v6.2.4/LICENSE)。其余包许可和运行时第三方声明从实际还原的官方包复制；不将这些许可用于重新许可本项目代码。

本版仅验证当前 Windows x64 主机上的离线运行与解压迁移；不是无任何系统组件的干净虚拟机验收。包不包含 NI-DAQmx，真实采集仍需单独安装驱动和设备验收。没有安装器、自动更新、代码签名或文件关联；普通用户双击 exe 即可使用。用户指南见[免安装包](../../docs/user-guide/portable-package.md)，耐久测试方法见[验证工具](../validation/README.md)。
