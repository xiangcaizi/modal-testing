# Storage

负责版本化工程保存/重开、FRF/CMP/CSV 编解码及数据完整性检查，实现 Core 的存储接口。

原始记录与后处理结果分开，缺失单位需要显式指定。格式规则维护在 docs/formats。

当前 Formats 已实现 FrfReader/CmpReader、等待明确单位的 FrfImport/CmpImport 和带物理行号的格式异常。支持 CMP 实模态、可缺省质量/刚度和多测点系数。导出和工程持久化尚未实现。
