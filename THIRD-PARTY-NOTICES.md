# 许可证与第三方声明

本项目独立编写的代码、文档、图解及自建教学数据，除文件另有说明外，Copyright (c) 2026 xiangcaizi and contributors，按 **GNU General Public License version 3 only（GPL-3.0-only）** 发布。完整条款见 [LICENSE](LICENSE)。本软件不提供任何担保。第三方组件仍遵循各自许可证。

## 随 Windows 软件包分发的组件

| 组件 | 版本 | 许可证及上游源码 |
| --- | --- | --- |
| MathNet.Numerics | 5.0.0 | MIT，[mathnet-numerics](https://github.com/mathnet/mathnet-numerics) |
| OxyPlot.Core / OxyPlot.Wpf / OxyPlot.Wpf.Shared | 2.2.0 | MIT，[oxyplot](https://github.com/oxyplot/oxyplot) |
| PDFsharp-WPF | 6.2.4 | MIT，[PDFsharp](https://github.com/empira/PDFsharp) |
| Microsoft.Extensions.DependencyInjection.Abstractions | 8.0.2 | MIT，[dotnet/runtime](https://github.com/dotnet/runtime) |
| Microsoft.Extensions.Logging.Abstractions | 8.0.3 | MIT，[dotnet/runtime](https://github.com/dotnet/runtime) |
| .NET Runtime / Windows Desktop Runtime | 10.0.14 | MIT 及随附第三方声明，[runtime](https://github.com/dotnet/runtime)、[wpf](https://github.com/dotnet/wpf)、[windowsdesktop](https://github.com/dotnet/windowsdesktop) |

软件包 `licenses/` 保留上述组件的许可证、版权声明、NuGet 元数据及运行时随附的第三方声明；确切版本与文件校验见 `package-manifest.json`。这些组件不因此改按本项目 GPL 重新授权。

## 驱动与文档资源

- NI-DAQmx 是独立安装的外部驱动，本仓库及软件包不分发 NI 驱动或厂商参考程序。使用 NI 硬件时，请从 NI 获取驱动并遵循其许可。
- 图解手册使用 Windows 提供的微软雅黑字体生成嵌入子集，不分发字体安装文件。字体及其嵌入部分保留 Microsoft 的权利，不作为本项目 GPL 授权的原创资源。
- `data/fixtures/interoperability/` 与图解手册练习由项目生成器独立创建，标记为非实测数据。公开仓库不包含原参考程序的 FRF/CMP 样例。

## 对应源码

软件版本对应的完整项目源码、构建脚本和依赖锁文件可从 [GitHub 发行页](https://github.com/xiangcaizi/modal-testing/releases) 获取。软件包 `SOURCE.txt` 记录构建提交及源码地址；开发环境与构建方法见 [docs/development.md](docs/development.md)。依赖版本由锁文件固定，第三方源码见上表及各组件随附元数据。
