# 通过 GitHub 分享软件

开源仓库：[xiangcaizi/modal-testing](https://github.com/xiangcaizi/modal-testing)。直接把链接发给使用者即可，无需邀请或申请仓库写入权限。

## 下载与使用

在 [0.78.12 发行页](https://github.com/xiangcaizi/modal-testing/releases/tag/v0.78.12) 下载；也可分享[最新发行版入口](https://github.com/xiangcaizi/modal-testing/releases/latest)：

| 附件 | 用途 |
| --- | --- |
| `ModalTesting-0.78.12-win-x64.zip` | 完整解压后运行 `ModalTesting.Desktop.exe`，自带 .NET 运行时 |
| `ModalTesting-0.78.12-UserGuide-and-Examples.zip` | 完整解压，打开 `开始阅读.html`，包含 52 页中文图解、四组离线练习、六份工程与参考结果 |
| `ModalTesting-0.78.12-Source.zip` | 与软件构建提交对应的源码、构建脚本及依赖锁文件 |
| `SHA256SUMS.txt` | 核对附件的 SHA-256 校验值 |

软件包与手册包须分别下载。源码归档不能代替 Windows 软件包。离线练习无需采集卡；实际采集须单独安装设备驱动。分享测量工程时，将 `.mtproj` 与同名 `.data` 文件夹一起复制。

0.78.12 工程格式为 v42，可读取旧工程，首次保存须另存升级；旧程序不能打开 v42 工程。软件标签和 Source 附件对应构建提交 `65665bb597228382f2d578c2c65cdf0535c0b0b0`，默认分支另有发布说明与下载入口更新。

## 开源许可

项目原创内容采用 [GPL-3.0-only](../../LICENSE)。允许使用、修改和商用；分发衍生软件须遵循 GPL，提供相应源码并保留许可声明。第三方组件的许可见 [THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md)。单纯下载和使用无需申请许可。

## 开发历史与更新

公开历史保留既有开发过程，但已清除无明确分发授权的原参考样例和原包标识文件，受影响提交编号因此改变。原始历史另行私有备份，不是公开下载内容。当前格式样例与手册练习均由本项目独立生成。

维护者后续提交并推送源码后，仍需为可运行版本重新构建软件、图解手册及源码归档，并发布匹配标签的 Release。源码推送不会自动更新软件包，软件目前也没有自动更新功能。新版完整解压到新目录，保留已有工程与记录。
