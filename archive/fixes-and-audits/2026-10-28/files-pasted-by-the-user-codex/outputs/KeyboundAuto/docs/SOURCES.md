# 核验资料与数据读取边界

核验日期：2026-10-28。以下引用均为维护者的原始仓库；固定提交用于说明本次核验范围，不能保证未来补丁兼容。资料检索与本机环境核验分开记录，后者见 [ENVIRONMENT.md](ENVIRONMENT.md)。

## 工程与 SDK

| 原始资料 | 本次核对内容 | 适用范围 |
|---|---|---|
| [SamplePlugin csproj](https://github.com/goatcorp/SamplePlugin/blob/b8477daaa678a5dd72cdcd4a32bc249d3c23a598/SamplePlugin/SamplePlugin.csproj) | 示例引用 `Dalamud.NET.Sdk/15.0.0` | 建立项目时的维护者示例 |
| [SamplePlugin Plugin.cs](https://github.com/goatcorp/SamplePlugin/blob/b8477daaa678a5dd72cdcd4a32bc249d3c23a598/SamplePlugin/Plugin.cs) | `IDalamudPlugin`、服务注入、UiBuilder 事件与 Dispose 注销 | 插件入口和界面生命周期 |
| [Dalamud.NET.Sdk Sdk.props](https://github.com/goatcorp/Dalamud.NET.Sdk/blob/18377d560976f9b200094b19441710486537433d/Dalamud.NET.Sdk/Sdk/Sdk.props) | 默认 `net10.0-windows`、x64；通过 `DALAMUD_HOME` 覆盖程序集目录；macOS 默认路径指向 XIV on Mac | SDK 本身有 macOS 目录分支；仍须以 Mac 实际构建结果验证 |

`net10.0-windows` 是当前宿主的托管目标框架；它不要求开发机安装 Windows 虚拟机。Mac 的原生 .NET SDK 与游戏中 Wine Windows x64 .NET 宿主承担不同职责。

## UI 与输入 API

| 原始资料 | 本次核对内容 |
|---|---|
| [IGameGui](https://github.com/goatcorp/Dalamud/blob/65765b2043c0a336bcd1c16a1b7154379d9f1065/Dalamud/Plugin/Services/IGameGui.cs) | `GetAddonByName` 返回 `AtkUnitBasePtr`；还有泛型指针重载；不沿用旧版 nint 返回值假设 |
| [IAddonLifecycle](https://github.com/goatcorp/Dalamud/blob/65765b2043c0a336bcd1c16a1b7154379d9f1065/Dalamud/Plugin/Services/IAddonLifecycle.cs) | 支持特定名称和全部 Addon 的事件注册；必须按注册方式和具体委托注销 |
| [IKeyState](https://github.com/goatcorp/Dalamud/blob/65765b2043c0a336bcd1c16a1b7154379d9f1065/Dalamud/Plugin/Services/IKeyState.cs) | 该接口暴露游戏按键状态，setter 文档规定非零值会抛异常；不能据此推断可提交文本字符 |

本机 API 还通过当前 DLL 的离线元数据进行核对。上面的 Dalamud 源码提交与本机定制宿主的程序集提交并不相同；编译和反射结果优先用于确认本机可用 API。

## 与本机 FFXIVClientStructs 对应的原始资料

精确提交：[`cff64c4ae999f8b2b9dae6b13da17d84b1d391a3`](https://github.com/aers/FFXIVClientStructs/commit/cff64c4ae999f8b2b9dae6b13da17d84b1d391a3)。这个提交来自本机程序集的 `AssemblyInformationalVersion`，并通过官方 Git 历史核对。

| 原始资料 | 已知信息 | 不能由此推断的内容 |
|---|---|---|
| [AgentModule.cs](https://github.com/aers/FFXIVClientStructs/blob/cff64c4ae999f8b2b9dae6b13da17d84b1d391a3/FFXIVClientStructs/FFXIV/Client/UI/Agent/AgentModule.cs#L436) | `KTGHud=397`；398 标为处理 KTG 输入但命名仍未知；另有 KTGEnterDialogue、KTGResult 枚举 | 对应 Agent 内部文字和进度字段 |
| [TerritoryIntendedUse.cs](https://github.com/aers/FFXIVClientStructs/blob/cff64c4ae999f8b2b9dae6b13da17d84b1d391a3/FFXIVClientStructs/FFXIV/Client/Enums/TerritoryIntendedUse.cs#L77) | `KeyboundBrawler=65` 的区域用途标识 | 当前已进入小游戏、已准备输入 |
| [InstanceContentDirector.cs](https://github.com/aers/FFXIVClientStructs/blob/cff64c4ae999f8b2b9dae6b13da17d84b1d391a3/FFXIVClientStructs/FFXIV/Client/Game/InstanceContent/InstanceContentDirector.cs#L121) | `KeyboundBrawler=23` 的玩法类别 | Director 专用数据布局 |
| [ida/data.yml](https://github.com/aers/FFXIVClientStructs/blob/cff64c4ae999f8b2b9dae6b13da17d84b1d391a3/ida/data.yml) | 存在 KTG Addon、Agent 的逆向类名，以及 GetKeyboundBrawlerDirector 名称 | 类名与运行时 AddonName 的一一对应、可跨版本使用的地址、目标字段语义 |

逆向数据库出现以下 Addon 类名：`AddonKTGEWord`、`AddonKTGIGaugeHp`、`AddonKTGEnemyCastBar`、`AddonKTGInput`、`AddonKTGEnterDialogue`、`AddonKTGResult`、`AddonKTGHudGaugeHp`、`AddonKTGHudLog`、`AddonKTGHudScore`、`AddonKTGHudTodo`、`AddonKTGPlayerName`、`AddonKTGPlayGuide`、`AddonKTGScreenTextFever`。它们只是优先查看的线索；真实的 AddonName 必须由生命周期事件或当前有效实例确认。

本次也检索了 [main 在 2026-10-25 的提交](https://github.com/aers/FFXIVClientStructs/tree/b72bc1f73e5f2b09ba460a9238fbf3b9a5bbeb3c)。该版本仍没有上述专用 C# 字段定义，因此不会用较新国际服结构覆盖国服宿主。

## 可用于探测的通用结构

| 原始资料 | 本次核对内容 |
|---|---|
| [AtkUnitBase.cs](https://github.com/aers/FFXIVClientStructs/blob/cff64c4ae999f8b2b9dae6b13da17d84b1d391a3/FFXIVClientStructs/FFXIV/Component/GUI/AtkUnitBase.cs) | `UldManager`、`RootNode`、`AtkValues` 和 `AtkValuesCount` 的通用容器 |
| [AtkTextNode.cs](https://github.com/aers/FFXIVClientStructs/blob/cff64c4ae999f8b2b9dae6b13da17d84b1d391a3/FFXIVClientStructs/FFXIV/Component/GUI/AtkTextNode.cs) | `NodeText` 是文本节点持有的 Utf8String；显示文案可能与可输入文本不同 |
| [AtkValue.cs](https://github.com/aers/FFXIVClientStructs/blob/cff64c4ae999f8b2b9dae6b13da17d84b1d391a3/FFXIVClientStructs/FFXIV/Component/GUI/AtkValue.cs) | `Type` 决定 union 的含义；字符串、数值、宽字符串与指针不能混用 |
| [FFXIVClientStructs README](https://github.com/aers/FFXIVClientStructs/blob/cff64c4ae999f8b2b9dae6b13da17d84b1d391a3/README.md) | 原生结构访问本质上 unsafe，库不替调用者保证对象和指针有效 |

工程应通过宿主版本的结构字段访问，不自行抄写偏移；只在已确认实例生命周期内读取有界的数据并复制为托管快照，释放后不可继续读取。指针可读性检查与数量限制不能证明数据具有“当前目标”语义，仍需游戏中逐字符与换目标对照。

## 仍待实机取得的证据

1. 进入、输入、换词、结算时实际出现的 AddonName、实例身份与生命周期。
2. 目标原始 UTF-8／SeString、显示文字与真正可输入文字的关系。
3. 已确认字符数、当前轮次或目标身份字段；重复词和多目标情况下仍能区分。
4. 一个字符、大小写、数字、标点的提交结果及对应游戏反馈。
5. Windows 与 Wine 各自的键盘布局、输入法和焦点变化表现。

以上资料没有任何一项证明自动打字已在本机或 Windows 游戏内成功。

## 字符传输核对

- [KEYBDINPUT（Microsoft）](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-keybdinput)：Unicode 字符以 VK_PACKET 经消息转换处理；不能推断游戏接受。
- [SendInput（Microsoft）](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput)：核对返回数量、键盘状态及注入限制。
- [Wine win32u/input.c](https://github.com/wine-mirror/wine/blob/master/dlls/win32u/input.c)：Wine 的输入 API 实现只说明路线可调查，不证明本游戏接受 VK_PACKET。
- [NuGet SDK版本列表](https://api.nuget.org/v3-flatcontainer/dalamud.net.sdk/index.json)：2026-10-28实际查询，稳定列表最高15.0.0；不将文档中较新开发分支当成本机宿主。

## 输入控件实际结构核对

本机ClientStructs元数据及精确cff64提交包含：

- [AtkComponentInputBase](https://github.com/aers/FFXIVClientStructs/blob/cff64c4ae999f8b2b9dae6b13da17d84b1d391a3/FFXIVClientStructs/FFXIV/Component/GUI/AtkComponentInputBase.cs)：RawString/EvaluatedString与OwnerAddon；IsActive注释仍是“Possibly IsFocused”，不作为焦点证明。
- [AtkUldComponentInfo](https://github.com/aers/FFXIVClientStructs/blob/cff64c4ae999f8b2b9dae6b13da17d84b1d391a3/FFXIVClientStructs/FFXIV/Component/GUI/AtkUldComponentInfo.cs)：分类需先确认BaseType=Component，再复制该结构读取ComponentType；AtkUldComponentDataBase本身没有类型字段。
- [AtkTextInput](https://github.com/aers/FFXIVClientStructs/blob/cff64c4ae999f8b2b9dae6b13da17d84b1d391a3/FFXIVClientStructs/FFXIV/Component/GUI/AtkTextInput.cs)：存在输入事件interface关联路径；本版没有增加对巨大AtkStage的全局复制，也没有以未知TextService字段推断IME。

IObjectTable.SearchByEntityId在API15存在，但成功lookup仍不能证明UI词条绑定；wrapper会复用且IsValid不保证身份稳定，当前版本没有以这些候选数值构造可信游戏身份。


### 输入提交回调的后续观测入口

同一固定提交的[AtkComponentInputBase.cs](https://github.com/aers/FFXIVClientStructs/blob/cff64c4ae999f8b2b9dae6b13da17d84b1d391a3/FFXIVClientStructs/FFXIV/Component/GUI/AtkComponentInputBase.cs)定义了`Callback(thisAddon, type, rawString, evaluatedString, eventKind)`，并将`InputCallbackType.Enter/Escape/FocusLost/TextChanged`分别命名为0/1/2/3。这是已命名的SDK接口，仍不是对当前KTG实例已经调用该回调的实机证明。

本版只记录生命周期内复制出的`CallbackEventKind`及`HasCallback`元数据，不保存回调地址，不改函数指针，也不调用回调。事件种类配置不等于已发生Enter。`InputCallbackResult.ClearText`只表示清空动作，不能证明词条命中；后续若增加callback观察，还必须保持原调用、验证真实KTG实例并单独查明玩法接受/拒绝反馈。


## 0.2.0来源工作流

用户提供桌面KeyKing 1.0.1.5二进制，作者字段为tynia，并明确确认本机可用后要求复刻。原DLL SHA-256：`7a399e33e13257544f91df2e2aa1945ebebd1ddab8e6fa127aa11eb3bb4e36e1`。本版依据其整词缓冲写入、Enter消息、间隔浮动、防暂离和报名/出发/退出逻辑实现；使用SDK组件类型和所有权校验，分帧释放输入，无Thread.Sleep。来源PDB没有SourceLink或Git提交，不能为其捏造源码仓库。参见[工作流和移植边界](KEYKING_WORKFLOW.md)。
