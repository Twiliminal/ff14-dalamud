# KeyKing 1.0.1.5 静态玩法审查

仅静态读取 DLL、manifest 和 ilspycmd 反编译结果；未加载插件、未执行构造函数、未启动游戏、未发送按键。

- DLL：`/Users/twiliminal/Desktop/FF14魔光键影插件/KeyKing/1.0.1.5/KeyKing.dll`
- SHA-256：`7a399e33e13257544f91df2e2aa1945ebebd1ddab8e6fa127aa11eb3bb4e36e1`
- 统一反编译目录：`work/keyking-decompiled`，工具 `work/tools/ilspy/ilspycmd`（input agent 安装/调用）。下述行号指该反编译副本，不是作者原始源码。

## 结论

版本声明为 API 15、net10.0-windows7.0；玩法代码使用当前宿主同名的 Dalamud/FFXIVClientStructs API，无需仅为 API 15 升级改写。但此结论只覆盖静态兼容性；原 DLL 在当前 Wine/实机是否能可靠工作，尚未执行验证。

现成插件确认了一种实际开发路径：直接填写 `AtkComponentTextInput.RawString`、`EvaluatedString` 后通过窗口消息发送 Enter。它没有逐字校准，也没有调用真正的小游戏 judge、读取提交结果、建立目标实体身份或等待明确 ACK。因此不能用现成插件推断这些语义已经验证。

## 实际状态机

`KeyKing/Plugin.cs:106–162`：

1. 仅 `GetAddonByName("KTGEWord") != null` 后递归读文本。
2. 等默认 800ms、浮动 ±10%（配置允许 200–10000ms / 0–100%），使用返回的 `words[0]`。
3. 发送 Enter。
4. 150ms 后写整词。
5. 再过 100ms 发送 Enter。
6. 再过 300ms 直接回到找词状态。

不存在游戏进度、canonical buffer 回读、输入控件焦点、身份保持、提交成功或失败判断。读取失败/写入未成功亦按固定延时进入后续状态。

## 目标读取边界

`KeyKing/Plugin.cs:419–460` 中的 `GetVisibleWords/CollectFromUld` 并未检查任何 `node->IsVisible()`、父级可见性或 addon 可见性；会递归每个 component 的 UldManager，加入所有非空 Text 节点，不限 NodeId20。命名为 VisibleWords 并不代表代码进行了可见性过滤。

因此在我们现有真实导出已经证实存在的隐藏 clone、保留旧词场景中，`words[0]` 可能是旧词/隐藏词；它没有实体ID、session、episode 或 generation，无法区分同文本的新目标。

## 输入写入边界

`KeyKing/Plugin.cs:374–405`：查 `KTGInput` 根 UldManager 中第一个 NodeType>=1000 的 component，从硬编码 node+192 取 component 指针，将其直接 cast 成 `AtkComponentTextInput*`。代码不验证 component 自身类型，只判断 reinterpret 后的 `EvaluatedString.StringLength` 在0..512，随即清空并分别 `SetString(text)`。

这能绕过操作系统对汉字输入的处理，但不证明正确选择了 TextInput、不保持组件内部光标/IME状态、未回读确认结果。仅长度范围不能证明对象类型。我们自己的实现应利用已核验 root7/TextInput 类型、当前实例生命周期和官方 InsertText/已证实接口，不能照搬任意 component cast。

`KeyKing/Plugin.cs:509–517` 的按键为 `SendMessage(user32.dll, WM_KEYDOWN/UP, vk, 0)`，同步消息之间 `Thread.Sleep(1)`，发生在 Framework.Update。Wine 行为由 input agent 单独核验；本报告不将 Windows 消息的存在等同于 Wine 实测成功。

## 默认行为和停止范围

`KeyKing/Configuration.cs`：Enabled 默认 false；AntiAfkEnabled 默认 true，间隔45秒；AutoDutyEnabled 默认 false。

`KeyKing/Plugin.cs:92–104`：防暂离和自动排本在 Enabled 检查之前执行。因此关闭“启用打字辅助”不等于停止所有自动键盘动作；刚加载新配置时 `_lastAfkTime=DateTime.MinValue`，首个 Update 就满足防暂离 Ctrl 的时间条件。

如果用户选择原样试用，应在实际加载前用配置关闭防暂离、自动排本，并且只启用所需功能。此处仅记录应有设置，不代表已加载或改写用户配置。

## 与当前本机 native RE 的交叉结果

现成 DLL 没有提供新的 ACK 或身份数据。当前 CN EXE 中，KTGInput Enter callback（RVA0x1706CD0）向外部 handler19 传 `[evaluated, raw]` 并总返回 ClearText1；handler19 有 command-handled 直接 true 分支。Agent398 judge（RVA0x10F8860）则遍历 active entity map，比较 Agent397 保存的两个词/alias，说明输入可匹配多个活动词中的任意一项。

judge 的文本 MATCH 分支调用 director 函数 RVA0xEC6660，但即使该调用返回 false，judge 仍返回 true（RVA0x10F8D46）。因此 handler19 Bool 至多是匹配/已处理结果，不能无条件叫服务器接受 ACK。只有 director 函数 true 后的分支发送 Input Int7 和 Word `[Int2, UInt entityId]` 刷新；这是真实控制流证据，而导出中的孤立 Int7/换词/分数不是独立 ACK。

原反汇编文件保持于 `work/native-ktg-audit/`，未向生产代码绑定这些地址或布局。
