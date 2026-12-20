# AutoLevel 开发日志（原 AutoCollect）

## 2026-12-20 · 1.11.2

1.11.1 的战斗记录确认水炮、白风可用。20:32:35 浓雾火蛟攻击角色，20:32:47 幼龙倒地，随后火蛟攻击搭档。20:41:10 山克芹尼攻击角色，20:41:25 转向搭档。两次都能看到普攻和飞翎雨，持续攻击却中断。20:47:17 和 20:47:32，青魔对 15.2 米外的骨颌火兵连续施法失败，陆行鸟仍在攻击。旧日志无法区分视线、射程和其他施法限制。

旧版本只给本场 FATE 的目标补法术，识别普通怪时也会漏掉只攻击搭档的敌人。现按本帧的角色、搭档实体、仇恨表和归属判断。遇敌时保留原场次，暂停本次寻路，临时使用单目标预设。清掉攻击者后立即复查原场，不等待整场脱战。不会用新目标顶替原采购单或捕获记录。青魔遇到射程或视线问题，或在 12 米外连续 3 秒攻击请求失败时，请 BossMod 靠近。范围法术会额外检查未列入可选目标的周边单位。

[野外自卫回放](../../tools/limited-job-tests/FieldThreatTests.cs)覆盖上述三种情况，以及换图、落地、补给中断、外部导航、搭档转移仇恨、倒地和手动停止。3,625 项离线检查、1,612 项国服数据检查和 120 项地图检查通过。Release 构建保留宇宙探索原有的一处可空参数警告。20:50:48 Mac 国服热加载后默认停止，已回读法书。新版的仇恨条目、实际施法和复杂地形走位尚未实战验证。

## 2026-12-20 · 1.11.1

20:08:51 抵达「无肉不欢」，20:12:27 抵达「云中水栖种」。两次都选中了本场目标，战斗记录显示飞翎雨间隔约 30 秒才再次发动，间隔内只有普攻。两次倒地均已返回，经验没有增加。第二场前使用野菜由玩家完成。此前已经确认库存换装、采购一件防具并穿上。

本机 BossMod 青魔循环未使用水炮，法书也未装备音爆和陆行鸟陨石。旧版要求 BossMod 候选队列为空才补水炮，冷却中的候选也能阻止施法。现在只在当前托管目标有效、游戏无读条、无待发动作且公共冷却可用时补法术。发出前再次核对已装技能、距离和可用性，日志区分读条和未确认请求。原选敌、移动和能力技交给战斗插件。未改动法书。

旧版到达圈内才检查搭档，落地即接敌时会错过召唤。改为出发前检查，短暂锁定时最多重试约 4.5 秒，已发出请求则等计时回读。热加载时玩家手动召出的搭档已有出场记录，野菜预检返回 579（当前状态无法使用），没有继续消耗野菜。

[青魔战斗回放](../../tools/limited-job-tests/BlueCombatTests.cs)按两场距离、换目标和技能配置模拟 45 秒，覆盖水炮、范围攻击、白风、吸血、技能不可用、读条延迟、起飞前召唤、手动召唤及停止。3,555 项离线检查、1,612 项国服数据检查和 120 项地图检查通过。Release 构建保留宇宙探索原有的可空参数警告。20:25:17 Mac 国服热加载，预检通过。实际命中、自动召唤和续时尚未实测。

## 2026-12-20 · 1.11.0

11:04:46，驯兽师在 FATE 结算后升至 50 级。11:04:49 已收回搭档，11:04:57 因无法确认旧主手入包而结束练级。旧版把收纳超时当作切职失败，后续倒地也失去了返回流程。现改为先等脱战，保留读图和倒地期间的接续状态。已发出切职请求但无法确认旧武器位置时，不再移动该武器，直接核对实际职业、主手和水晶。只有仍是驯兽师时才有限次重试换装。

13:45:03，55 级青魔开始单练。至 13:50:42 共五次在黑风海途中遇敌倒地，13:50:52 手动停止，经验增加为零。旧版复活后重新选中同一处高等级地图，补装又排除了黑风海。现在青魔默认找适级 FATE，避开单挑首领，空档打普通怪。手动启用黑风海后，在当地倒地一次就退出该路线。第二次近期倒地即记录装备复查，复活后先用库存，按需采购。手动停止、登出或重载都不会自动开跑。

[路线与接续回放](../../tools/limited-job-tests/BlueFieldTests.cs)覆盖换装前后倒地、旧主手确认延迟、黑风海遇敌、补装后恢复练级、战斗插件接管和手动停止。3,474 项离线回放及规则检查、1,576 项国服数据检查和 120 项寻路检查通过。青魔 1～79 级每级两张候选地图均核对了活动数据，共检查 30 张地图的 106 个目的地。Release 构建保留宇宙探索原有的一处可空参数警告。游戏关闭后完成部署。套装回读、实际购买、场次刷新及青魔战斗效果仍待实机验证。

## 2026-12-19 · 1.10.2

21:48:32，驯兽师从东拉诺西亚起飞点前往「死者代言人」。这段约 767 米的路线耗时 15.141 秒。旧版在 8.5 秒时因位置不变而撤销委托，21:48:41 把仍在计算的导航判为其他脚本接管，结束了练级。21:48:47 旧路线才交给移动模块，角色随后滞留在岩壁边。

初次求路单独计时，最长 35 秒。检查 vnavmesh 计算状态和 SimpleMove 待交付状态，避免两者切换时丢失路线归属。卡住后先取消自己的 CBT 任务，核对迟到路线的终点。正常移动、读条、战斗、其他插件的导航和付款步骤有独立处理。正式练级开启返回时，角色能行动后优先使用「返回」，确认读图、换区或实际位移再重新选场。返回不可用时沿用传送开关、冷却和次数限制。补给遇阻先核对耐久和库存。手动停止、登出、切角色和其他任务真正接管仍然有效。

[路线回放](../../tools/limited-job-tests/RouteRecoveryTests.cs)覆盖长路线、迟到的结果、飞行受阻、冷却、无关确认框、手动停止和返回后再次获得经验。[补给回放](../../tools/limited-job-tests/SupplyResumeTests.cs)覆盖补给导航中断、付款回读、已有防具不重买。2,712 项离线检查、1,375 项国服数据检查和 100 项地图检查全部通过，覆盖 25 张地图和 86 个目的地。Release 构建保留宇宙探索原有的一处可空参数警告。

Mac 国服热加载后驯兽师升至 35 级。「白色巨塔」没有可用地面路径，22:35:14 自动改选「黄道巨蟹」。22:35:41 客户端报 90002 并登出。重新连接并加载本批补给修复后，22:37:46 在空中重新开始练级，插件自动使用返回，22:37:55 到达南部林区。22:38:19 进入「黑市的总管」，经验从 29,291 增至 50,989。22:39:56 耳部耐久降到 39%，开始自动修理。22:40:50 已修好 8 件装备，最低耐久恢复到 100%。22:41:15 进入库尔札斯的「冷血」并继续战斗。

原岩壁阻挡、冷却时改用营地水晶、青魔黑风海接续和补给途中被卡均只完成回放。服务器断线受客户端登录状态限制，本次通过原客户端重新登录并点开始，没有添加自动登录。

## 2026-12-19 · 1.10.1

1.10.0 的实机日志确认，驯兽师于 21:10:04 买到棉布腿套，21:10:09 已穿上。21:10:12 从南部林区杂用商人附近飞向「液化现象」，只前进约 3 米便悬停。21:10:35 CBT 取消本次移动，练级又从同一处发起长距离飞行。21:10:38 vnavmesh 重试该路线，练级将它识别成其他脚本的路线而停止。另一次慢走发生在游戏步行图标亮起时，切回跑步后图标消失。

新版在本次临时采购清单启动前启用 GBR 地面导航，结束、取消或失败时还原。正常入库或遇敌后确认已成交都先走地面，离开交互点 25 米再按原规则赶路。起飞后在原地受阻，先收尾本次导航、回到起飞处落地，再从地面离开。不同终点、其他 CBT 任务及游戏的步行开关保持原样。

[采购路线回放](../../tools/limited-job-tests/MerchantTravelTests.cs)覆盖卡点、换路、已成交不重买、恢复经验以及其他导航接管。[接口检查](../../tools/limited-job-tests/ServiceTests.cs)覆盖恢复原设置、换配置、启动异常和未落地保护。2,607 项离线检查、1,373 项国服数据检查和 100 项地图检查通过。25 张缓存地图包含 86 个目的地。从南部林区复活点到上次实际购买位置的地面路线完整。直接寻路到摊位坐标会在约 3.6 米处终止，高差 0.05 米，在 GBR 交互范围内。离开时 8 个方向中有 7 个可通行出口。

Release 构建通过，宇宙探索模块原有一处可空参数警告。Mac 国服卫月于 21:28:20 热加载 1.10.1，保留手动停止状态。21:28:26 练级重新开始，正常飞往两场临危受命，完成一次倒地返回，21:31:09 升至 33 级。两处无地面网格的场次被跳过并继续换图找怪。新版尚未实机跑完采购与离店流程。地图连通性无法保证实际起飞一定避开场景物件。

## 2026-12-19 · 1.10.0

32 级驯兽师在 20:46:13、20:48:13 两次倒地，分别于 20:46:25、20:48:21 复活。重新开始后于 20:49:33、20:51:19、20:56:11 倒地，第三次返回后暂停。两轮均没有采购记录。

旧版倒地清空低血计数。旧的职业任务设置也会让驯兽师采购保持关闭，即使开启也只给空位买低级防具。新版独立记录第二次倒地后的检查，脱战恢复后先换库存，再按实际穿着复核。只保存同角色、同职业、同等级尚未完成的检查，不保存订单，不自动开跑。已明确关闭采购的配置仍然有效。

[倒地回放](../../tools/limited-job-tests/DeathGearTests.cs)覆盖两次倒地、延迟复活、已有防具、可用装备箱、缺空间、缺金币、受击重报、已购不重买、恢复经验及第三次倒地暂停。[客户端检查](../../tools/limited-job-tests/ClientGear.cs)核对 195 件普通金币店防具。2,576 项离线检查和 1,373 项国服数据检查均通过。Release 生成成功，原有宇宙探索模块仍有一处可空参数警告。

Mac 国服卫月 15.0.4.0 热加载通过。首次启动检查与装备预检同帧用时约 58 毫秒，分帧后再次加载未见同一告警。32 级驯兽师实机预检得到 844 金币的棉布腿套，未启动采购。实际商人路线、扣款、穿戴和持续练级仍待实战确认。

## 2026-12-19 · 1.9.7

**实机：19:46:29「传送被战斗打断」后 5 秒上传送到达，被误判「已手动切换地图」终止（1.9.6）。**

- 1.9.1 的打断分支立刻清掉 `_travelZone` 并退回次数；如果实际传送已经发出并到达，下一帧换图检查发现 `_travelZone != f.Zone` 且不在补给挂起，直接 `Stop("已手动切换地图")`。
- 修复：打断时保留 `_travelZone`，只记 `_travelPaused` 和 `_travelWait`，清 `_travelAt`。之后：到达目标地图走换图分支接受并清 `_travelPaused/_travelWait`；仍在原地且 `Calm(f)` 才作废本次（找 FATE 回本图，否则退次数交给 `InCampZone` 重试）；战斗中不 return，让 `Fight` 处理接敌。换图接受时不再重复扣次数。
- 测试：`TravelResumeTests` 更新重传时序，并新增 `TravelArriveAfterInterrupt`（打断后到达被接受、不重传）。
- 验证：离线 2,507 项通过，Release 构建通过。

## 2026-12-19 · 1.9.6

**「等待落地」期间改为自动重试降落，并能强制落地。**

- 原来 `ContinueFlight` 在 `WaitingForLanding && f.Flying` 时直接 return，只能等玩家手动落地。新增 `RetryLanding(f)`：由 `WaitForLanding` 重置 `_waitRetryAt` / `_waitRetries`；滞空时每 `WaitRetryMs = 6000` 毫秒重试，角色忙或读条时延后 1 秒。前 2 次把降落点设为当前位置并调用 `_game.Land()`（走 `CheckLanding` / 备用落点）；第 3 次起在骑着坐骑时 `_game.Ride(false)` 下坐骑强制落地，之后每 12 秒重试。落地后由原有 `!f.Flying` 分支清状态并写「已确认落地，继续练级」。`ClearFlight` 同时清 `_waitRetryAt` / `_waitRetries`。
- 测试：`LandingRecoveryTests` 两处按住场景更新为新的动作序列（两次重传降落 → 下坐骑强制落地 → 12 秒重试）。
- 验证：离线 2,504 项通过，Release 构建通过。未进游戏验证。

## 2026-12-19 · 1.9.5

**实机：东萨纳兰 19:07:42 飞行状态下提示「请先落地再继续」结束练级（1.9.4）。**

- `Tick` 中 `if (f.Diving || f.Flying && _landing == null) Stop("请先落地再继续")` 把「没有进行中的降落」的飞行状态当成终止条件。检查触发时刚打完一场野外怪，上一段没有发起自己的飞行，飞行标记仍在。
- 修复：`Flying && _landing == null` 时不再停止，而是 `_nav.Cancel()`，把 `_landing = _flightFrom = f.Position`、清 `_transit` / `_waitingForDismount`、`_landingSince = f.Now` 并请求 `_game.Land()`，之后由 `ContinueFlight` / `CheckLanding` 确认、重试和选备用落点。降不下来只会进入 `WaitForLanding` 等待手动落地，不会结束练级。`Diving` 仍停止（不在本次范围）。
- 测试：`LandingRecoveryTests` 增加飞行残留用例（请求降落、滞空重试、落地后不停止）；`Program.Safety` 的停止清单把 `Flying=true` 换成 `Diving=true`。
- 验证：离线 2,504 项通过，Release 构建通过。已部署待热加载，未实机复测。

## 2026-12-19 · 1.9.4

**实机：修理确认框被误判「提示或金额不符」，练级终止（1.9.3 日志 18:42:02）。**

- 截图显示弹窗为「要修理当前所有装备吗？\n费用：42」，42 后面是金币图标（U+E049）。`GearPolicy.RepairPrompt` 原来只用 `TrimStart('\uE049')` 去掉开头的图标，数字后的图标留在字符串里，`int.TryParse` 失败（这是 1.9.0 加的三阶段校验里的既有 bug，之前没走到真实修理弹窗）。
- 修复：去掉所有私用区字符（U+E000–U+F8FF）和 `,` `，` 再解析。估价改为 `RepairAllowance(estimate, gil) = min(gil, estimate + max(50, estimate/2))`，寻路途中耐久继续下降时不会被误拒。失败时 `FieldRepair` 先用 `Visible()` 把原始提示写进日志。
- 测试：`CareTests` 加入截图原样的「费用：42\uE049」、图标在前、千位分隔符、超出容许范围拒绝和日志转义用例。
- 验证：离线 2,501 项通过，Release 构建通过。已部署待热加载，未实机复测。

## 2026-12-19 · 1.9.3

**把 1.9.2 仍会停止的三种补给情况改成有限等待后恢复。**

- 潜水：`PollService` 不再 `f.Diving` 即停。`_divingSince` 记录潜水起点，补给继续推进（完成收尾时也等 `!f.Diving`）；超过 `DiveLimitMs = 120000` 才停止。挂起（`ServicePaused`）时 `Tick` 在水下不停止，有战斗就 `DelegateEngagement`，用 `Hold(..., DiveLimitMs)` 等上岸。
- 换装失败：`RetryEquipment`。`Upgrade` 返回 `Blocked`、或采购后 `Equipped` 仍为假时，`_nextAction = f.Now + 3000` 重试，最多 `MaxEquipTries = 3` 次；仍失败则把 `_gearLevel = f.Level`、`_nextOwned = f.Level + 1`、`_checkedEmergency = true`，保留现有装备继续练级，已买的防具留在背包不重买。
- 部分入库：`ResumePurchase` 按每件 `Owns` 拆开；已入库的行组成新 `_order` 走换装，未入库部分 `PurchaseBudget.Release(price)` 退回额度，不补买。
- 测试：`SupplyResumeTests` 潜水用例改为等待并在 2 分钟后停止；`CareTests` 的 `missing` / `blocked` 改为继续练级且不二次下单；`PurchaseResumeTests` 增加换装重试后放弃继续练级。
- 验证：离线 2,496 项通过，Release 构建通过。未进游戏验证。

## 2026-12-19 · 1.9.2

**采购遇敌也改为挂起恢复；补给途中换图不再误停。**

- `PollService` 遇敌不再区分修理和采购：都调用 `Suspend`（采购时 `LimitedGame.Cancel` 停掉 GBR 临时清单）。采购保留 `_order` 和预留额度，记 `_buyWait`。
- `ResumePurchase`（`Tick` 中位于换装 / 耐久检查之前）：稳定脱战（`Calm`）后用新接口 `IFieldSupply.Owns` 核对每件防具。全部已有 → `_gearLevel = 0`，由 `PrepareEquipment` 换装并按原逻辑核对 `Equipped`；全部没有 → `PurchaseBudget.Release` 退回额度、清 `_order`，`_buyRetry` 下一帧重新 `TryEmergency`（`Quote` 会排除已有和已穿的部位）；部分有 → 停止。`IFieldSupply.Cleaning` 为真（GBR 临时清单未删）时 `Hold` 等待。`MaxBuyBreaks = 3`，第 3 次打断后本次练级不再购买。`_buyWait/_buyRetry` 期间 `CheckWear`、`PrepareEquipment` 直接返回，避免误判「未穿上」或同时发起修理。
- 倒地（开启返回）时若有采购单，改为 `_buyWait`，复活后照样核对背包。
- `LeaveServiceZone`：补给挂起或完成时若 `f.Zone != _zone`，接受当前地图并设 `_return`。`Tick` 的换图检查在 `ServicePaused`（`_serviceWait/_serviceResume/_buyWait/_buyRetry`）时同样接受，覆盖「挂起后 GBR 已发出的传送才落地」。这是 1.9.0 修理挂起遗留的同类问题。
- 新增 `tools/limited-job-tests/PurchaseResumeTests.cs`（未成交重买一次、已成交只换装、清单收尾等待、3 次后放弃、倒地复活核对、异地挂起修理、迟到的传送落地）；`SupplyResumeTests` 的采购用例改为断言挂起。
- 仍会停止的：补给途中潜水（位置异常）、部分防具入库（无法判断）、换装后未穿上（不会重复购买）。
- 验证：离线 2,489 项通过，Release 构建通过。未进游戏验证。

## 2026-12-19 · 1.9.1

**预先修掉 1.9.0 记下的同类问题：传送被战斗打断终止练级。**

- `LimitedSession.Tick` 的 `_travelZone` 分支原来在 `f.Combat` 时 `Stop("传送未完成")`（找 FATE 的传送除外）。传送读条被受击打断属于瞬时中断（AGENTS.md §5.1），现在作废本次尝试：清 `_travelZone` / `_scoutPending`，退回 `_teleports`，清 `_travelAt` 让冷却不再挡住重试，记 `_travelWait`。之后 `Fight` 照常处理已接敌目标或委托 BossMod。
- `InCampZone` 在重新 `BeginTravel` 前要求 `Calm(f)`（连续 2 秒脱战，与修理恢复共用 `_calmSince`）。超过 30 秒仍未到达的非找图传送仍停止。倒地复活时清 `_travelWait`。
- 新增 `tools/limited-job-tests/TravelResumeTests.cs`：驯兽师 Lv30 发出传送 → 受击 → 32 秒战斗期间不重复传送 → 脱战不足 2 秒不传送 → 2.3 秒后重新传送 → 到达营地继续练级。修复前该文件 6 项失败。
- 验证：离线 2,459 项通过，Release 构建通过。未进游戏验证。

## 2026-12-19 · 1.9.0

**已修复 1.8.2 的「修理途中遇敌终止练级」，并改名为 AutoLevel。**

### 修复

- `FieldSupply.PollService` 原来把 `f.Combat || f.Diving` 合并成一个 `Stop` 分支。现在：潜水仍停止；购买（`_order != null`）遇敌仍停止，文案改为「购买途中遇敌」；修理遇敌改为调用 `IFieldSupply.Suspend(f)` 挂起本次修理（`FieldRepair.Cancel` 只停止自己发起的导航），清除 `Servicing`，记 `_serviceWait` / `_serviceResume`，保留会话。后续 `Fight` 只处理已接敌目标（`AttackingMe`），没有目标时 0.9 秒后委托 BossMod（`DelegateEngagement`）。
- 稳定脱战：`Tick` 顶部维护 `_calmSince`（`f.Combat` 时清零）。`CheckWear` 在重新发起修理或继续确认前要求连续 2 秒脱战（`CalmMs = 2000`）；期间若还有 `_enemy` 结算，先让 `Fight` 收尾。
- 三阶段：`FieldRepair.Phase` 为 `Navigate` / `Pay` / `Done`。`Navigate` 挂起后丢弃，脱战后重新读取耐久再发起；`Pay` 时确认框还在则保留 `_fix`，脱战后只继续确认；确认框已关闭且耐久未恢复视为没修过，重新发起；`Done` 只收尾关窗。`_requested && Wear >= Full` 时无论弹窗是否存在都不再点击确认（原先要求 `popup == null`），避免重复付款。
- `LimitedSession.Stop` 在 `Servicing || _serviceWait || _serviceResume` 时都调用 `_supply.Cancel()`，防止挂起后的 `_fix` 泄漏。
- `FieldRecovery.Recover`：开启倒地返回时，补给途中倒地改为取消补给并走返回点；未开启返回时仍直接停止。复活后清掉 `_serviceWait/_serviceResume`。
- 新增 `tools/limited-job-tests/SupplyResumeTests.cs`（回放 1.8.2 时间线、三阶段、采购/潜水仍停、手动停止/换角色/外部接管保持停止、倒地返回）和 `ServiceTests.RepairFlow` 的付款后耐久恢复用例。`CareTests` 的 `combat` 用例不再断言「遇敌即停止」。

### 为什么之前反复出问题（Codex 的固定模式）

1. **单线程时间驱动状态机 + 大量隐式阶段**：`LimitedSession.Tick` 有 30 多个标志和计时器（`_lastJump < 1400`、`_nextAction = +600`、`_settleAt`、`_noVictimSince`…），修理的「导航 / 已请求付款 / 已完成」只是 `_step` 和 `_requested` 的副产物。每次线上观察到新时间线就加一个 `if`，分支之间的交互（`Servicing` 早于 `Fight` 返回）没人检查。
2. **遇到意外状态就 `Stop` 整轮**：`Combat`、`Diving`、`Busy`、`Zone` 等瞬态标记被当成终止条件。会话一停，`LimitedController.Update` 就保存进度并清空 `_run`，再没有恢复路径。
3. **测试跟随实现而不是需求**：`CareTests` 的 `combat` 用例直接断言「停止并 cancelService」，把 bug 固化成了期望；`World` 替身只喂手工帧，通过也不代表真实时间线成立。
4. **重度反射外部插件私有成员**（GBR `CraftingTasks`、`VendorBuyListManager`、CBT、BossMod），接口变化只能靠游戏内踩坑发现；错误信息又把不同条件合并成一条。
5. **验证只到编译 / 短时实测**：修理全流程、连续过夜、满级切职从未完整跑过。

对应约定已写进 `AGENTS.md` §5.1。后续接手请先读那里，再改 `LimitedJobs/`。

### 改名

- `AutoCollect` → `AutoLevel`：命名空间、类名（`AutoLevelPlugin` / `AutoLevelConfig`）、程序集、目录 `plugins/auto-level/`、标签前缀 `autolevel-v`。
- 命令：主命令 `/al`、`/autolevel`，保留 `/ac`、`/autocollect` 别名；`/level`、`/craftlevel` 不变。
- 配置：`~/.xlcore_cn/pluginConfigs/AutoCollect.json` 已复制为 `AutoLevel.json` 并把 `$type` 改为 `AutoLevel.*`；旧 devPlugins 目录改名为 `AutoCollect.bak-1.8.2`，避免新旧插件同时加载。新路径 `~/.xlcore_cn/devPlugins/AutoLevel/1.9.0/AutoLevel.dll` 已于 2026-12-19 14:07（游戏已关闭）直接写入 `dalamudConfig.json`：`DevPluginLoadLocations` 路径与昵称、`DevPluginSettings` 键（沿用 StartOnBoot / 自动重载 / WorkingPluginId）、`DefaultProfile` 的 InternalName 都已改为 AutoLevel，原文件备份在 `~/.xlcore_cn/backups/dalamudConfig.before-autolevel-*.json`。

### 验证与残留

- 离线：`dotnet run -c Release` 2,452 项通过；`AutoLevel.csproj` Release 构建通过（1 个既有警告 CS8604）。
- 未进游戏验证：修理挂起/恢复、付款后不重复点击、倒地返回、配置迁移后的插件加载。
- 同类问题：`LimitedSession.Tick` 的 `_travelZone` 分支在 `f.Combat` 时仍会 `Stop("传送未完成")`（非找 FATE 的传送被打断）。已于 1.9.1 修复。

## 2026-12-19 · 1.8.2（已于 1.9.0 修复）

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
| 06:54:31.146 | 插件输出「补给途中遇敌或潜水，请检查角色位置」，随后记录本轮结束。累计 37 轮，增加 82,205 经验。 |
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

## 2026-12-19 · 1.9.8 全量停止逻辑改为自动恢复

- 审计 `LimitedJobs/*.cs` 全部 `Stop(...)` 调用，把中断类分支改为等待/重试/换目标后继续练级（详见根目录 CHANGELOG 1.9.8）。保留的停止均为明确终止条件：手动停止、角色/职业切换、排本/副本、满级、经验数据异常、长期无经验、传送额度用完、倒地返回/三次倒地、其他脚本接管、缺少水炮等配置问题。
- 更新受影响的离线用例为恢复语义，`tools/limited-job-tests` 2,507 项通过；构建并部署到 devPlugins 热加载。

