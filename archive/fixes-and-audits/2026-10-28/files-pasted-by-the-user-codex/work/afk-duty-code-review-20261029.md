# 0.2.0 防暂离与自动排本：只读代码结论

本轮只记录，不修改 AFK timer，不发送按键，不推断服务器处罚规则。

- `Plugin.cs` 每帧在 `Controller.LastSnapshot?.IsActive == true` 时把 `nextAntiAfk` 改为当前时刻加间隔。控制器 Paused/Error/Stopped 时 `Tick` 不刷新采样，Pause/Stop 也不清 LastSnapshot，所以旧的 active 采样可以永久压住 Ctrl，离开小游戏后也可能继续压住。
- Ctrl/Num0 的低层辅助通道还会拒绝 active 或未知文本编辑器；修 timer 不等于保证 Ctrl 一定发出。
- 两个插件都只发送窗口按键消息；没有读取服务端 AFK 活动确认或处罚回执，不能声称 Ctrl 已被服务器认可为活动。
- KeyKing 的 SelectYesno 仅按整窗文字含“参加”点“是”，会匹配包含“取消/放弃参加”的文字；它也会对任意 ContentsFinderConfirm 点“出发”，不核任务名。
- 0.2.0 已增加反向意图词、KTG 标题/请求关联和出发标题检查，没有显式 Decline/Withdraw/取消按钮分支。七秒重试是再次申请回调，不是显式取消，但没有服务器排队状态确认。
- 两者都按 KTGResult 可见及“退出”按钮发点击，没有独立任务完成状态门。0.2.0 还在 KTGEWord/KTGInput 的进行中检查之前处理 KTGResult。因此存在“结果页如果提前可见，就发退出点击”的代码路径；它是否立即离开、是否另有确认以及结果页能否提前出现，现有代码均不能证明。
- 现有代码不能把这些动作与本次 Duty Finder 申请限制建立已证实因果关系。

后续 AFK/排本修复单独处理，本轮 0.2.1 优先元数据布局加载异常及用户指定的作者、图标、中文说明。
