# 本机运行时间线（只读核查，已停止进一步调查）

核查对象：`/Users/twiliminal/.xlcore_cn/logs/dalamud.log`、轮转的 `dalamud.old.log`，以及已有 KeyboundAuto 自动报告。所有本地时间均为2026-10-29 / UTC+08:00。仅记录与两个插件直接相关的证据，省略玩家名、队伍名、网络载荷和 URL。

根据最新指示，后续先完成作者、图标和中文说明；不继续调查 AFK/惩罚，不读取更多数据，不修改代码。输入初始化异常由 input agent 处理。

## 插件与事件时间线

| 时间 | 证据 | 原日志位置 |
|---|---|---|
| 01:28:15 | KeyboundAuto 0.1.2加载，日志明确自动输入关闭 | old:10316 |
| 01:52:48 | KeyKing加载完成 | old:10553 |
| 02:01:40.732–02:02:18.985 | KeyKing记录56次目标/填词 | old:10587–10890 |
| 02:02:26.163、.367 | KeyKing两次记录结果页“自动退本: 点击退出” | old:10894–10895 |
| 02:02:57.476→02:02:58.530→02:03:04.692 | KeyKing申请参加→点击出发→其本地超时重试 | old:11062–11064 |
| 02:06:36 | 旧游戏会话卸载KeyboundAuto和KeyKing | old:12391–12395 |
| 02:09:23.359 | 新会话KeyKing加载完成 | current:80 |
| 02:12:53.716–02:32:52.587 | KeyKing共377条填词记录；由多段活动词条过程组成 | current:970–5691 |
| 02:19:47.465、.670 | KeyKing两次“自动退本: 点击退出” | current:3240–3241 |
| 02:20:27.916→02:20:32.165、.367 | KeyKing申请参加→两次点击出发 | current:3278–3280 |
| 02:27:55.387 | KeyKing“自动退本: 点击退出” | current:5457 |
| 02:31:03.997→02:31:05.326→02:31:11.001 | KeyKing申请→出发→其本地超时重试 | current:5479–5481 |
| 02:32:52.587 | 当前日志最后一条KeyKing“注入文本” | current:5691 |
| 02:33:05.186–02:35:09.684 | 8次KeyKing“点击申请参加”，各后约7秒记“排队超时，重新尝试” | current:5695–5756 |
| 02:35:22.468 | 当前日志最后一条KeyKing NPC交互 | current:5761 |
| 02:52:12.499–02:52:13.577 | KeyKing开始、完成卸载 | current:5824–5825 |
| 02:54:11.812 | KeyboundAuto0.2.0加载，日志明确typing OFF | current:5861 |
| 02:58:50.808 | KeyboundAuto因更新异常停止 | current:5869–5877 |

在02:09新会话至02:52卸载之间，可确认活动自动流程来自KeyKing；KeyboundAuto0.2.0直到02:54才加载。此前旧会话中的KeyboundAuto0.1.2自动报告为IDLE、无profile，属于诊断路径，不能将KeyKing的目标/退本行为归到新版KeyboundAuto。

## 02:58:50输入初始化故障

当前日志5870–5877与最新自动报告同时记录：

```text
TypeInitializationException: KeyboundAuto.Input.KeyboundGameInput
  ArgumentException: AtkStage cannot be marshaled as an unmanaged structure;
  no meaningful size or offset can be computed.
  Marshal.OffsetOf
  KeyboundGameInput..cctor() : line 23
  ReadGlobalFocus() : line 258
  TryAuxiliary(...) : line 68
  Plugin.OnUpdate(...) : line 222
```

这是已证实的运行异常：使用`Marshal.OffsetOf`求AtkStage字段偏移触发静态初始化失败。触发调用来自附加操作读取全局焦点，不能归咎于用户未采集、未校准或AFK操作。

最新报告 `keybound-auto-20261028-185850-834.json`（文件名UTC，实际本地02:58:50）状态：

- `CaptureVersion=0.2.0`
- `State=Stopped`，`SubmissionAttempts=0`，`LastGameState=null`
- `SecondaryPaused=true`；排本已关闭；`RuntimeStatus=自动操作已停止`
- 自动报告成功保留了`plugin-loaded`与`framework-error`；自动写盘并未吞掉该故障。
- 8200个探测frame中没有KTG关键采样，候选与当前Addon列表为空。没有证据表明这次新版加载已在小游戏内执行过整词提交。

## 已知退出与不能推出的因果

旧自动报告 `keybound-auto-20261028-180226-880.json` 在02:02:26.300捕获可见`KTGResult`，含“魔光键影/成绩/退出”等标签，随后隐藏并Finalize；与KeyKing两次自动退出日志吻合。这支持该次操作是结果页自动退出。报告中的玩家行已省略。

KeyKing静态实现仅在可见`KTGResult`中点“退出”；其“排队超时”是本地7秒定时器，不是服务器取消申请或惩罚事件。日志有重复申请/出发动作，不能据此推出重复取消。当前及轮转日志中未找到相关“点击是”记录、取消申请记录、服务器惩罚文本、长时间未操作/强制退出原因记录。

02:32最后一轮填词之后没有对应结果页自动退出日志，不能把它推定为正常结果退出，也不能直接判定为AFK强退。现有证据不足以定位服务器惩罚的具体时间、触发原因或持续时间。未提出让用户补采或截图的要求。
