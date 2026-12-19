# AutoCollect 开发日志

## 2026-12-19 · 1.8.2

**未修复：驯兽师去修理时再次进入战斗，整轮练级终止。** 角色在 27 级停下，约 10 秒后已脱战，但练级会话已被清除。截至 12:55 未见自动接续。游戏和卫月仍在运行。

### 版本与现场

- Mac 国服，代码基线 [`eaa63f1`](https://github.com/Twiliminal/ff14-dalamud/commit/eaa63f174ea42f191b29905bff4d29caa2a61656)，标签 `autocollect-v1.8.2`。本次仅补记录，未改代码或重新启动练级。
- [1.8.0～1.8.2 变更记录](../../CHANGELOG.md)涵盖设限特职练级、CBT 飞行与战斗、跨图找 FATE 和空档打怪。CBT、vnavmesh 和 BossMod 负责移动及战斗，GatherBuddyReborn（GBR）负责修理。练级不托管 QST。
- 驯兽师 26 → 50，满级后切青魔。跨图、空档打怪、倒地返回、自动修理均开启，耐久阈值 40%。最近一次背包记录余 11 格，高于 5 格保护线。
- 前一次热加载恰逢飞行，本机通过一次性辅助代码让 CBT 落地后执行 `/level start`。该辅助代码未打入发行包，不能据此认定发行版能在飞行中重载后自行恢复。

### 停止前后的记录

下表对齐卫月日志与 IINACT 网络事件，时间为 2026-12-19 UTC+9。只保留与故障有关的字段。

| 时间 | 观察 |
| --- | --- |
| 06:35:24.825 | 驯兽师从 26 级重新开始。06:45:20 升到 27 级。 |
| 06:52:39～06:53:35 | 从南部林区换到东萨纳兰，CBT 接管「妖花前线」（FATE 409）。 |
| 06:54:28.751～29.874 | CBT 释放单场任务，BossMod 处理已接敌目标。IINACT 先记录到 FATE 100%，随后移除该场次。 |
| 06:54:30.115 | 插件记录脱战，释放临时战斗控制。同一时间检测到耳部耐久 39%，开始修理。 |
| 06:54:30.140～30.647 | 预计修理费 42 金币，GBR 开始向修修扎诺所在区域 130 的水晶 9 传送。没有到达、扣费或修理成功的证据。 |
| 06:54:30.900 | IINACT 事件 260 的角色战斗标记从 0 变回 1。 |
| 06:54:31.146 | AutoCollect 输出「补给途中遇敌或潜水，请检查角色位置」，随后记录本轮结束。累计 37 轮，增加 82,205 经验。 |
| 06:54:39.200～41.119 | 角色受到「种弹投射」，随后战斗标记回到 0。未见重试修理或下一轮练级。 |

### 代码与测试

1. [LimitedSession.Tick](LimitedJobs/LimitedSession.cs#L183) 在 `Servicing` 为真时调用 `PollService` 并返回。[FieldSupply.CheckWear](LimitedJobs/FieldSupply.cs#L24) 在脱战后即允许开始修理。
2. [FieldSupply.PollService](LimitedJobs/FieldSupply.cs#L112) 将 `f.Combat || f.Diving` 合并为同一个终止分支。战斗标记和受击记录支持本次是重新接敌。当前报错文本无法单独区分两个条件。
3. [LimitedSession.Stop](LimitedJobs/LimitedSession.cs#L92) 取消补给。[LimitedController.Update](LimitedJobs/LimitedController.cs#L186) 随后调用 [Stop](LimitedJobs/LimitedController.cs#L121)，保存进度并清空 `_run`。之后即使脱战也没有会话继续检查耐久。
4. [CareTests.cs 第 148～156 行](../../tools/limited-job-tests/CareTests.cs#L148-L156) 的 `combat` 用例明确要求停止并取消补给。旧测试通过只能说明符合当时的断言，不能证明遇敌后会恢复。该组的 `dead` 用例也应结合 [倒地返回设置](LimitedJobs/FieldRecovery.cs#L50) 单独评估。

### 接手时优先验证

- 用 [World 测试替身](../../tools/limited-job-tests/World.cs) 回放上表。覆盖刚脱战就再次接敌、传送发出后遇敌、脱战约 10 秒后恢复。预期仅处理已接敌目标，保留练级会话，稳定脱战后重新读取耐久，再决定是否续修。
- [修理步骤](LimitedJobs/FieldRepair.cs) 和 [补给入口](LimitedJobs/LimitedSupply.cs) 需要区分导航、已请求付款、已完成三种情况。确认耐久已恢复时不重复付款，不接管其他任务的导航或确认框。不要把采购和潜水一并改成无条件重试。
- 验证修好后能回到适级区域并再次取得经验。驯兽师和青魔共用补给逻辑，青魔相同场景尚未实测。手动停止、换角色、其他插件接管后应保持停止。
- [离线测试说明](../../tools/limited-job-tests/README.md)提供运行方式。现有短时实测覆盖换图、野怪战斗和重新接场。修理全流程、连续过夜和满级自动切职尚未验证通过。
