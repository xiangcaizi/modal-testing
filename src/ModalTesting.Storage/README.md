# Storage

负责版本化工程保存/重开、FRF/CMP/CSV 编解码及数据完整性检查，实现 Core 的存储接口。

原始记录与后处理结果分开，缺失单位需要显式指定。格式规则维护在 docs/formats。

当前 Formats 已实现 FrfReader/CmpReader、等待明确单位的 FrfImport/CmpImport 和带物理行号的格式异常。支持 CMP 实模态、可缺省质量/刚度和多测点系数。Projects 写入 .mtproj 版本 5（原始敲击、谱结果、独立硬件电压与敲击频响拟合），兼容读取版本 1—4；严格校验、异步取消及同目录临时文件替换保持有效。实际采样率保留 double，旧谱指纹定义保持不变。敲击拟合源指纹额外覆盖谱密度，重开恢复转换输入与残差。仅使用系统 JSON 库，不增加第三方包。FRF/CMP/CSV 导出尚未实现。
