# NI 安装包与缓存迁移记录

完成时间：2026-11-05 15:09（北京时间）。适用于本开发主机，NI Package Manager 26.8.1、NI-DAQmx 26.8.0。

## 迁移结果

| 内容 | 当前位置 |
| --- | --- |
| NI-DAQmx 在线安装器 | `F:\NI\Installers\ni-daqmx_26.8_online.exe` |
| NI Package Manager 缓存实际目录 | `F:\NI\PackageCache` |
| NI 继续访问的逻辑路径 | `C:\ProgramData\National Instruments\NI Package Manager\packages` |
| 已安装程序、共享组件与驱动 | 保留原安装位置，包括 Program Files、Program Files (x86) 和 Windows 系统目录 |

缓存逻辑路径现在是指向 F 盘实际目录的 Windows 目录联接（Junction）。NI 仍使用原路径，后续写入该路径的缓存文件实际保存在 F 盘。本次没有修改浏览器的全局下载目录；安装器原先位于 `E:\ChromeDownLoads`。

这是 Windows 文件系统重定向，并非 NI 官方提供的缓存路径设置。当前 NI Package Manager 配置列出 `nipkg.cachepackages` 缓存开关，但未提供缓存目录配置项；该开关保持 `true`。依据：[NI Package Manager 命令行文档](https://www.ni.com/docs/en-US/bundle/package-manager/page/cli-package-manager.html)、[Microsoft 目录联接说明](https://learn.microsoft.com/en-us/windows/win32/fileio/hard-links-and-junctions)。

## 实际验证

- F 盘为本地固定 NTFS 分区；迁移前后缓存均为 175 个 `.nipkg` 文件，总计 2,272,457,154 字节（约 2.12 GiB）。逐文件 SHA-256 一致。
- 缓存目录与文件原有访问权限已保留。
- 经 C 盘逻辑路径写入临时验证文件，确认实际落在 F 盘，随后删除验证文件。
- 使用 `nipkg get-from-cache` 成功读取已安装的 `ni-daqmx` 包，并核对输出文件 SHA-256 与缓存源一致。
- 迁移前后已安装包清单一致。
- 验证通过后，已删除 C 盘原缓存备份以及 E 盘原安装器。C 盘释放约 2.12 GiB，完成时可用约 28.03 GiB；后者随系统运行变化。
- F 盘安装器与原文件 SHA-256 一致：`81A5A83323569318AF6E7E0E5D80E5BD0FCB202C2956F9839EF0CBA8933DDB79`。

迁移未执行软件升级、卸载或硬件采集。该次验证覆盖当前缓存读写；尚未通过新一次 NI 软件安装/升级验证后续安装流程。

本机完整清单、逐文件校验值与结果位于 `artifacts/hardware/ni-cache-migration-2026-11-05/manifest.json` 和 `result.json`，这些临时环境记录不提交 Git。迁移脚本位于 `artifacts/hardware/migrate-ni-cache.ps1`，仅用于这次迁移，不应在迁移完成后再次运行。

## 使用与回退

保持 F 盘可用及盘符不变。通过 C 盘逻辑目录删除内容也会删除 F 盘缓存；不能把逻辑目录当作另一份缓存副本。NI Package Manager 重大升级或修复后，应检查该目录仍为指向 F 盘的联接。

如需恢复缓存到 C 盘：

1. 停止 NI 安装、更新操作，确认 F 盘可读且 C 盘空间足够。
2. 将 F 盘缓存复制到 C 盘同一父目录下的新普通暂存目录，保留权限，并核对文件数量与逐文件 SHA-256。
3. 确认原 `packages` 路径确实是指向 `F:\NI\PackageCache` 的目录联接，然后仅移除联接本身，不能递归删除其内容。
4. 将已验证的 C 盘暂存目录改名为 `packages`，重新验证 NI 缓存读取。
5. 验证成功前保留 F 盘副本；成功后再决定是否清理。

回退必须在具备相应权限的环境中执行；本次仅记录回退方法，未执行回退。
