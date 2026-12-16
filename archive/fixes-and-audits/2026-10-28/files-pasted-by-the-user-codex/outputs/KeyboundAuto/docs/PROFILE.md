> 0.2.0整词主流程不使用本文件中的profile配置。以下保留旧通用读取框架的开发参考；正常使用无需填写或人工校准。

# 以实机采样确定读取配置

首轮实机已确认国服玩法需要输入汉字后按Enter提交。下面的通用单Addon/逐字符框架尚不能表达该玩法的完整提交确认协议；不要靠填写推测索引绕过这个缺口。0.1.1继续采集多目标、输入缓冲和事件数据，尚无可信国服profile。

本工程不附带已验证的魔光键影字段。`profiles/unverified-template.json` 的空名称与 -1 索引刻意无效，不能直接启用。禁止把示例数字、逆向类名或文本 hash 当作真实映射。

插件显示配置目录；在该目录创建 `profile.json`，然后点击“重新读取 profile.json”。加载配置会停止自动化并清除本会话字符校准。国服、国际服、语言、游戏补丁、Dalamud 和 ClientStructs 的配置应独立维护。

| 字段 | 必须取得的实机证据 |
|---|---|
| `AddonName` | 生命周期事件捕获的真实名称，不是推测的类名 |
| `Runtime` | 从插件导出的 `Runtime` 对象原样复制；游戏版本、区服、语言、Dalamud版本/MVID、ClientStructs版本/MVID全部匹配 |
| `Evidence` | 记录采样文件、验证时段、字段变化、重复词/切换/失败/结算的对照结论；至少12字符并不意味着内容已被程序独立证实 |
| `SemanticsVerified` | 只有人工完成真实语义对照后才能设为 true；这是操作者的证据声明 |
| `TargetNodePath` | 探测器显示的完整路径，例如其实际捕获的 root/…；只允许唯一且祖先可见的节点 |
| `TargetValueIndex` | 与节点路径二选一。必须是真正可输入的原始纯文本；节点来源时此值保持 -1 |
| `EnteredCountIndex` | AtkValue 中由游戏确认已接受的字符数；不能用本地发送计数或动画百分比 |
| `SessionIndex` | 游戏会话/局次标识的标量整数。不是在配置中硬编码某次会话的值 |
| `SequenceIndex` | 游戏目标/轮次序号的标量整数；相同文字重复时仍更新。不能使用文字内容、倒计时或进度来伪造身份 |
| `PhaseIndex` | 游戏阶段标量整数，需要完整实测映射 |
| `ActiveTargetCountIndex` | 实际活跃输入目标数的标量整数，不能凭 UI 看起来只有一行就固定填1 |
| `PhaseMap` | JSON 键是实测阶段整数，值只能为 `Unknown`, `Inactive`, `Preparing`, `Active`, `TargetComplete`, `Completed`, `Failed` 中确切名称；必须有 `Active` |
| `ProgressIsUnicodeScalarCount` | 必须确定单位为 Unicode scalar/Rune；UTF-8字节、UTF-16 code unit 和显示字形计数不能混用 |

输入需要目标身份 `(游戏session, Addon生命周期世代, 游戏sequence, slot)`。当前通用读取器只接受单个活跃目标（slot=0）；多目标会停止，需先找到可靠的当前slot/目标选择语义后扩展读取器。

配置中五个数字字段必须是不同且位于0–127的 AtkValue 索引。当前通用适配器只支持**同一 Addon 的文字节点或标量 AtkValue**；若目标、进度或序号实际位于其他 Addon、StringArrayData、NumberArrayData、Agent 或 Director，需要依据已捕获证据新增对应 `ITargetReader`，不能强行把别处数据映射到不相干的索引。没有可靠的阶段/会话/序号来源时，保持无可信目标即可。

探测窗口可显示 SeString 解码后的文字与原始十六进制，但带格式载荷的文字仍标记 `plain=false`，通用读取器拒绝输入。需要结合实测区分可输入部分、格式部分和显示替换后，再实现专门解析器；不会用正则擅自删除文字。

所有读取仍需满足：生命周期内当前实例、可见、无截断/失败、500ms以内；原始目标与进度一致。profile 指纹失配不降级、不自动套用其他地区配置。

如果游戏在最后一个字符后立即换目标，以至于看不到旧目标的进度+1，本版本会停止并报告未确认切换。只有实机证明边界反馈协议后，才能扩展该逻辑；不能把换目标本身当作已确认所有旧输入。
