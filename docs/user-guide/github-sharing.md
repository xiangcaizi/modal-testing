# 通过 GitHub 分享软件

正式仓库：[xiangcaizi/modal-testing](https://github.com/xiangcaizi/modal-testing)，保持私有。软件、图解手册与练习从 [0.78.1 发行页](https://github.com/xiangcaizi/modal-testing/releases/tag/v0.78.1) 下载。

## 邀请指定人员

1. 获取对方的 GitHub 用户名。
2. 在仓库打开 **Settings → Collaborators → Add people**。
3. 找到并核对对方账号，发送邀请。
4. 对方接受邀请并登录后，即可查看源码和完整开发历史，并下载 Releases 附件。

个人私有仓库的协作者同时拥有读取和写入权限，不能在这种仓库中只授予只读权限。若需要严格只读源码访问，应使用组织仓库的 Read 角色；如果对方只需运行软件，也可直接把软件和手册两个 ZIP 私下分享，无需开通仓库访问。详见 GitHub 的[邀请步骤](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/repository-access-and-collaboration/inviting-collaborators-to-a-personal-repository)与[个人仓库权限](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/repository-access-and-collaboration/permission-levels-for-a-personal-account-repository)。

## 使用者下载哪些文件

| 发行附件 | 用途 |
| --- | --- |
| `ModalTesting-0.78.1-win-x64.zip` | 完整解压，运行 `ModalTesting.Desktop.exe`；自带 .NET 运行时 |
| `ModalTesting-0.78.1-UserGuide-and-Examples.zip` | 完整解压，打开 `开始阅读.html`；包含中文 PDF、信号练习与参考工程 |
| `SHA256SUMS.txt` | 对照两个 ZIP 的 SHA-256 校验值 |

GitHub 自动生成的 Source code 是源码归档，不能代替 Windows 软件包。GitHub 下载的手册压缩包采用英文文件名，内部手册和练习均为中文。离线练习无需硬件；实际采集仍需对应设备驱动。分享测量工程时还须带上同名 `.data` 文件夹。

## 开发历史与后续更新

本地 `main` 已关联 `origin/main`。首次上传保留原有 129 个开发提交的内容、作者、日期和提交编号，随后分享说明的修改以新提交追加。`v0.78.1` 标签指向软件包实际构建来源 `3c4c92d1f9973c2ed5767f33380ea8edfb6288d2`；后续文档提交不会改写该标签。

后续代码修改先提交，再同步到 GitHub；重新构建可用版本后，应另建版本标签和 Release，同时上传匹配的软件包及手册。源码推送不会自动更新已发布的软件包，软件也没有自动更新功能。

首次提供的空仓库使用 SHA-256，与本地 SHA-1 历史不兼容。为保留原提交编号，该空仓库保留为 `modal-testing-empty-sha256-20261203`，在正式地址创建了兼容的私有仓库。空备份没有代码，不是分享入口。
