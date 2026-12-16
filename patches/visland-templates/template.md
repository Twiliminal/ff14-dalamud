# FF14 国服 Mac · Visland 无人岛魔改 + Sonar 大型 FATE 播报 —— 修改说明（给 AI 用）

> 这份文件写给另一台电脑上的 AI 助手，用来**复现或继续修改**这些插件。
> 读者应能：编译并安装改好的 Visland、把 Sonar 调成只报大型 FATE，并在此基础上继续开发。
> 末尾附有**完整补丁**和两个脚本，本文件本身就能完成全部修改（另附的 zip 只是省去从 wiki 重新生成数据）。

---

## 0. 给 AI 的工作守则（使用者的偏好，务必遵守）

1. **不要让用户反复退出/重启游戏。** 能用卫月"重载插件"解决的，就不要让他重启。
2. 游戏运行时**不要直接改 `dalamudConfig.json`**（卫月退出时会覆盖它）。新插件需登记时，让用户在游戏里 `/xlsettings` → 实验性 → 开发插件加载位置 里添加 DLL 路径。
3. 要把新功能**塞进一个已有插件**（例如为了省去新登记）之前，**先说清楚放在哪个插件、为什么**。也可以做成独立插件，让用户选。
4. 用中文、简洁地和用户沟通；用户不是程序员。

---

## 1. 环境

| 项目 | 值 |
|---|---|
| 客户端 | FF14 国服，macOS，XIVLauncher-CN（Wine） |
| 卫月（Dalamud） | API 15，目录 `~/.xlcore_cn/` |
| 卫月编译库 | `~/.xlcore_cn/dalamud-local/<版本>/`（当时为 `15.0.4.0-character-entry`，内含 `Dalamud.dll`、`FFXIVClientStructs.dll`、`Lumina*.dll`） |
| 开发插件目录 | `~/.xlcore_cn/devPlugins/<插件名>/<版本>/` |
| 插件配置 | `~/.xlcore_cn/pluginConfigs/<插件名>.json` |
| 日志 | `~/.xlcore_cn/logs/dalamud.log` |
| 依赖插件 | **vnavmesh**（已装，提供寻路 IPC）、TextAdvance（含自制 `/npctalk` 自动对话扩展，可选） |
| 编译工具 | .NET 10 SDK（没有就装到用户目录：`curl -sSL https://dot.net/v1/dotnet-install.sh \| bash -s -- --channel 10.0 --install-dir ~/.dotnet`） |

Wine 下卫月看到的路径是 `Z:\Users\<用户名>\...`，对应 macOS 的 `/Users/<用户名>/...`。

---

## 2. Visland 修改

### 2.1 基线

- 上游仓库：<https://github.com/awgil/ffxiv_visland>
- 基线提交：`49b1b3e1c07ba250fd9678a7c20e9732496b6bc1`（2026-11-15，"nullable"）
- 附录 C 的补丁已验证：在该提交的干净克隆上 `git apply --check` 通过。

### 2.2 改了什么（按功能）

**A. 全局强制 vnavmesh 寻路**
- `GatherRouteDB` 新增 `ForceNavmesh`（默认 `true`，存配置）。
- `GatherRouteExec.Start()` 和每个路径点：`Pathfind = wp.Pathfind || RouteDB.ForceNavmesh`。原因：wiki 上的老路线 JSON 没有 `Pathfind` 字段，反序列化成 `false`，于是走直线撞墙。
- 设置页新增复选框「始终使用 vnavmesh 寻路」。vnavmesh 没加载时，原代码会自动退回直线走。

**B. 内置 60 条无人岛路线**
- 嵌入资源 `Gathering/Data/IslandRoutes.json`（`visland.csproj` 里 `EmbeddedResource`，LogicalName `visland.Gathering.Data.IslandRoutes.json`）。
- 来源：官方 wiki 的中文路线页和英文路线页，按「第一个点坐标 + 点数」去重。分两组：`无人岛·中文wiki路线`（33 条）、`无人岛·英文wiki路线`（27 条，名字译成中文并加后缀「（英文wiki）」）。
- `GatherRouteDB.ImportBundledIslandRoutes()`：按名字跳过已有路线。`BundledIslandRoutesVersion`（当前 1）存配置，**首次加载自动导入一次**（在 `Plugin` 构造里调用）；设置页另有「导入全部无人岛路线（60 条）」按钮。
- 数据文件可用附录 A 的脚本从 wiki 重新生成，结果与当前文件**逐字节一致**（已验证）。

**C. 界面汉化**
- 只替换界面上显示的字符串：`ImGui.*`、`ImRaii.*`、`UICombo.*`、`HelpMarker`、`DrawSection`、`TextV`、`[Description]`、窗口标题 `base("...")`、`TableSetupColumn`、`ChatGui.Print`。
- **没有改**：`##` 后面的 ImGui ID、配置字段名（如 `"Routes"`、`"Radius"` 也用于 JSON 读写）、日志、异常、命令名、Discord 剪贴板解析（`ClipboardParser` 里的 `"Cycle "`）。
- 枚举 `Movement`、`InteractionType` 加了中文 `[Description]`，`/visland` 的帮助文字也翻成了中文。

**D. 「开拓向导」（半自动无人岛开拓）—— 新文件 `Gathering/IslandGuide.cs`**

入口：`/visland` 窗口第一个标签页「开拓向导」→「一键开始开拓」，或命令 `/visland guide`（也接受 `向导`、`开拓`），`/visland guide stop` 停止。运行状态存在 `GatherRouteDB.IslandGuideRunning`，插件重载后自动继续。

每帧逻辑（`Update`）：
1. 读 `MJIManager.Instance()->IslandState.CurrentProgress`（当前开拓目标，对应 Excel 表 `MJIProgress` 的行号），`CurrentRank`、`CurrentXP`。
2. `MJIProgress` 行的 `Unknown3..7` 是所需素材（`MJIItemPouch` 行号，255 = 无），`Unknown8..12` 是对应数量。背包数用 `InventoryManager.GetInventoryItemCount`。
3. **缺素材** → 切到收获模式（`AtkCallback.Fire("MJIHud", false, 11, 0)` 加 `ContextIconMenu`，与原 `CompatModule` 相同）→ 从采集点数据库挑能出这种素材的最近节点 → vnavmesh 走过去 → `TargetSystem.OpenObjectInteraction`。采过的点冷却 4 分钟。
4. **需要建造**（progress 5 小岛木屋、24 开拓工房）→ 走到管理板并打开菜单，**由用户手动**选择建造：
   - 小岛木屋管理板 EObj `2013004` @ (-265, 41, 225)
   - 1 号据点设施管理板 EObj `2013005` @ (-281, 41, 244)
5. **需要做工具**（`CraftSteps`：4→石斧 KeyItem 1，23→石锤 2，34→碎岩设备 15，41→真厉害级碎岩设备 19）→ 用 `MJIManager.IsKeyItemUnlocked` 判断做没做；没做就提示用户打开「开拓制作」，做完自动继续。
6. **调查山脉 / 山洞**（progress 31 / 39）→ 全自动跑到调查点交互：山脉 EObj `2013388/89/90`，山洞 `2013520/21/22`。
7. **播种、浇水、捕兽、喂食** → 提示用户手动完成；播种浇水、喂食前先带到耕地或牧场（`ManualAreas`）。
8. 其他目标 → 用正则从目标文字里提取 NPC 名（「向X报告」「听取X的说明」「委托X整地」「交给X」）→ 走到 NPC 旁交互；对话翻页交给 TextAdvance `/npctalk`。同一步对话 3 次没推进就停下，提示用户。
9. **自由开拓阶段**（目标含「按照自己的想法」「开拓到极致」）→ 经验够了（`CurrentXP >= MJIRank.ExpToNext`）就去找猫耳小员升级，否则采集任意节点刷经验（可关）。

数据（从国服客户端 Excel 表导出，已写进代码）：
- NPC 坐标（地图 1055）：猫耳小员 3 处、耕种小员、放牧小员、开拓小员 1 号、贸易小员、监工小员、探险小员 3 处。
- 采集点中文名 → 产出素材 ID 对照表 `NodeItems`（例：棕榈树 → 棕榈叶 37551 / 棕榈原木 37561 / 椰子 39225）。
- 采集点数据库 `Gathering/Data/IslandNodes.json`：269 个点，从路线里 `InteractWithOID == 2012985` 的路径点提取；名字是 wiki 原文英文，代码里 `EnToCn` 转成国服中文名。

**E. 寻路与防卡住（向导内）**
- **出发前先算路**：先用 `vnavmesh.Nav.Pathfind` 拿到整条路线，**终点离目标超过容差（采集点 4 米、NPC 7 米、区域 10 米）就判定走不到**，跳过 30 分钟，再用 `Path.MoveTo` 走。原因：vnavmesh 找不到路时会给出到「最近可达点」的路线（例如崖底），角色就贴着墙走。
- **候选点过滤**：只用数据库里验证过的点；视野里看到的其他点，只在高度差 < 5 米、距离 < 40 米时才用；挑点时把高度差按 3 倍权重算进距离。
- **卡住处理**：每 1.5 秒移动 < 0.5 米算一次卡住 → 第 1 次跳 → 第 2 次重新规划路线 → 第 3 次把目标周围 12 米的点拉黑 30 分钟，换目标。
- **建筑变化自动重建寻路地图**：每 5 秒对 `MJIManager` 的 Landmark/Building/Farm/Pasture/Cabin 摆放数据和 `IslandState` 的地标、木屋等级做哈希，有变化就 `Nav.Rebuild`（60 秒内最多一次）。界面上也有手动「重建寻路地图」按钮。

### 2.3 编译与安装

```bash
git clone https://github.com/awgil/ffxiv_visland && cd ffxiv_visland
git checkout 49b1b3e1c07ba250fd9678a7c20e9732496b6bc1
git apply visland-changes.patch            # 附录 C 的内容另存为这个文件
mkdir -p ffxiv_visland/Gathering/Data
# 二选一：用 zip 里的两个 JSON，或用附录 A 从 wiki 重新生成
git clone --depth 1 https://github.com/awgil/ffxiv_visland.wiki.git ../visland-wiki
python3 build_island_data.py ../visland-wiki ffxiv_visland/Gathering/Data
cd ffxiv_visland
~/.dotnet/dotnet build visland.csproj -c Release -p:Version=0.0.0.161 \
  -p:DalamudLibPath="$HOME/.xlcore_cn/dalamud-local/<版本>/"
```

产物在 `bin/Release/`：`visland.dll`、`visland.json`、`visland.deps.json`（另可拷上游的 `icon.png`）。

安装：
1. 拷到 `~/.xlcore_cn/devPlugins/visland/<任意版本目录>/`。
2. **第一次**需要用户在游戏里登记：`/xlsettings` → 实验性 → 开发插件加载位置，添加 `Z:\Users\<用户名>\.xlcore_cn\devPlugins\visland\<版本目录>\visland.dll`，保存，然后在 `/xlplugins` 里启用。如果插件商店里也装了 Visland，要先禁用，避免冲突。
3. 以后更新：**覆盖同一目录里的文件即可**。这个开发插件开着「自动重载」，卫月检测到文件变化会自己重载，不用用户操作。

验证（看 `dalamud.log`）：
- `[LocalPlugin] Finished loading visland`，之后没有 `[ERR] ... visland`
- 首次：`[visland] Imported 60 bundled island routes`
- 向导：`[IslandGuide] ...`；vnavmesh：`Kicking off pathfind ...`

### 2.4 已知限制 / 未验证
- 建造菜单打开后，若 `/npctalk` 的「自动选第一项」先替用户点掉，需要在打开管理板时暂停自动选项（尚未遇到，也没处理）。
- 制作工具、摆放建筑、播种浇水、捕兽喂食仍需手动，用户当时选择了「半自动」方案。
- 升级默认找猫耳小员，未实测。
- 只在国服客户端、0 级起步测过前几步；更高阶段的流程是按游戏数据写的，没有实跑过。

---

## 3. Sonar 修改（只报全服大型 FATE）

Sonar（作者 Sonar Team，卫月官方插件仓库）**不开源**，所以只改它的配置文件。

目标效果：
- 所有狩猎怪（各版本 B/A/S/SSMinion/SS）都不报。
- 只把 **11 种全服大型 FATE（共 33 个 FATE ID）** 发到聊天框，范围是**整个大区（猫小胖）**，播报自带可点的地图链接（点了会插旗）。

FATE ID 是从国服 `Fate` 表里筛出来的：`Unknown8 == True`（全服 BOSS 标记）且开场画面为 #37/#33、非尤雷卡，再去掉节日活动。

| FATE | ID |
|---|---|
| 上古斗神——奥丁 | 196–207 |
| 传说的魔兽／受伤的魔兽——贝希摩斯 | 505, 506 |
| 长须豹女王（雷兽/逆袭/幻影） | 902–907 |
| 传说中的雷马——伊克西翁 | 1103–1105 |
| 九尾妖狐——玉藻御前 | 1106–1108 |
| 灾厄的古塔尼亚（准备决战/深海讨伐战） | 1431, 1432 |
| 激斗畏惧装甲之秘密武器 | 1464 |
| 兽道诸神信仰：伪神降临 | 1763 |
| 侵略兵器召回指令：破坏侵略兵器希 | 1855 |
| 蛇王得酷热涅：荒野的死斗 | 1871 |
| 亩鼠米卡：盛装巡游皆大欢喜 | 1922 |

**关键坑：Sonar 卸载（关闭/重载）时会把内存里的配置写回文件。** 所以：
1. 先让用户在 `/xlplugins` 里**关掉** Sonar，看到日志 `Finished unloading SonarPlugin`；
2. 再运行附录 B 的脚本（会自动备份原配置）；
3. 再让用户**打开** Sonar。

可以写个后台循环，盯着日志里的 `Finished unloading SonarPlugin` 自动执行脚本，这样用户只需「关、等 3 秒、开」。注意 macOS 的 `wc -l` 输出带前导空格，别直接拿去拼 `tail -n +N`。

其他说明：
- 范围枚举 `Sonar.Enums.SonarJurisdiction`：0 Default，1 None，2 Instance，3 Zone，4 World（本服务器），**5 Datacenter（大区）**，6 Region，7 Audience，8 All。
- 脚本把 Sonar 日志级别设成 Debug（1），但卫月自己的日志级别是 Information（2），**Sonar 的调试信息不会出现在 `dalamud.log` 里**。想恢复默认，把 `LogLevel` 改回 3。
- Sonar 的原理：装了 Sonar 的玩家自动上报身边的狩猎怪和 FATE → 服务器（`api.ffxivsonar.com`）汇总 → 转发给同大区的其他用户。只有大区里有人正好在附近，才会有播报；国服用户少，漏报和延迟是正常的。
- 可以检查游戏进程是否连着 Sonar 服务器：`lsof -nP -a -p <ffxiv_dx11 进程号> -i TCP`，看有没有到 `api.ffxivsonar.com`（Cloudflare）443 端口的连接。
- 用户也可以 `/sonarconfig` 手动改（Hunts 页、Fates 页），但同样要先改好再重载。

### 待办（用户说「下次再做」）
在后台记录大型 FATE 播报：监听聊天，把含这 11 种 FATE 名字的消息连同地图链接坐标写进文本文件，另外扫描 `FateManager.Fates` 记录当前地图出现的大型 FATE。
- 用户希望**做成单独插件**，或者先说明后再放进已有插件。
- **Dalamud API 15 的聊天事件签名变了**：`IChatGui.ChatMessage` 现在是 `OnHandleableChatMessageDelegate(IHandleableChatMessage msg)`，用 `msg.LogKind`、`msg.Sender`、`msg.Message`（`SeString`）取数据，旧的 `(XivChatType, int, ref SeString, ref SeString, ref bool)` 签名编译不过。地图链接用 `message.Payloads.OfType<MapLinkPayload>()`。

---

## 附录 A：`build_island_data.py`（从 wiki 生成路线和采集点数据）

```python
#!/usr/bin/env python3
"""Rebuild Gathering/Data/IslandRoutes.json and IslandNodes.json from the public Visland wiki.
Usage: git clone --depth 1 https://github.com/awgil/ffxiv_visland.wiki.git wiki
       python3 build_island_data.py wiki <path-to>/ffxiv_visland/Gathering/Data"""
@@BUILD_SCRIPT_BODY@@
```

## 附录 B：`sonar_big_fates.py`（Sonar 只报大型 FATE；只能在 Sonar 关闭时运行）

```python
@@SONAR_SCRIPT@@
```

## 附录 C：Visland 完整补丁（基于上游提交 `49b1b3e`，不含两个 JSON 数据文件）

另存为 `visland-changes.patch`，在仓库根目录执行 `git apply visland-changes.patch`。

```diff
@@PATCH@@
```
