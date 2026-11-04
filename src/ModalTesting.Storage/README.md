# Storage

负责版本化工程保存/重开、FRF/CMP/CSV 编解码及数据完整性检查，实现 Core 的存储接口。

原始记录与后处理结果分开，缺失单位需要显式指定。格式规则维护在 docs/formats。

当前 Formats 已实现 FrfReader、FrfImport 和带物理行号的 FrfFormatException；CMP、导出和工程持久化尚未实现。
