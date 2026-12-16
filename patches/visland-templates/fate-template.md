# FF14 国服 · Sonar 只播报全服大型 FATE —— 修改说明（给 AI 用）

> 这份文件写给另一台电脑上的 AI 助手，用来把 **Sonar** 插件调成：**狩猎怪一概不报，只报 11 种全服大型 FATE（奥丁、贝希摩斯等），范围为整个大区，播报带可点的地图坐标。**
> 读者应能：照做完成修改、验证结果，并了解下一步可选的「后台记录」功能怎么做。

---

## 0. 给 AI 的工作守则（使用者的偏好，务必遵守）

1. **不要让用户反复退出/重启游戏。** Sonar 只需在卫月插件列表里「关闭 → 打开」一次。
2. 要把新功能**塞进别的已有插件**之前，先说清楚放在哪个插件、为什么；也可以做成独立插件，让用户选。
3. 用中文、简洁地和用户沟通；用户不是程序员。

---

## 1. 环境

| 项目 | 值 |
|---|---|
| 客户端 | FF14 国服（大区：猫小胖），macOS，XIVLauncher-CN（Wine） |
| 卫月（Dalamud） | API 15，目录 `~/.xlcore_cn/` |
| Sonar | 卫月**官方插件仓库**安装（作者 Sonar Team），不开源，只能改配置 |
| Sonar 配置文件 | `~/.xlcore_cn/pluginConfigs/SonarPlugin.json` |
| 日志 | `~/.xlcore_cn/logs/dalamud.log` |

Windows 或其他启动器路径不同：找 `pluginConfigs/SonarPlugin.json` 所在目录即可。

---

## 2. 要报的 FATE（11 种，共 33 个 FATE ID）

从国服客户端的 `Fate` 表筛出：`Unknown8 == True`（全服 BOSS 标记）、开场画面为 #37/#33、非尤雷卡，再去掉节日活动类。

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

用户提到「拿青蛙套的 BOSS」，还没确认对应上表哪一个；如果对不上，问用户 FATE 名字后再加。

---

## 3. 修改步骤

**关键坑：Sonar 卸载（关闭/重载）时会把内存里的配置写回文件，覆盖你的修改。** 所以必须按这个顺序：

1. 让用户在游戏里输入 `/xlplugins`，**关闭 Sonar**。
2. 等日志出现 `Finished unloading SonarPlugin`。
3. 运行附录 A 的脚本（会自动备份原配置为 `SonarPlugin.json.bak-时间戳`）。
4. 让用户**打开 Sonar**。

省事的做法：先在后台跑一个循环，盯着日志里的 `Finished unloading SonarPlugin`，一出现就自动执行脚本。这样用户只需「关、等 3 秒、开」。
（macOS 的 `wc -l` 输出带前导空格，别直接拿去拼 `tail -n +N`；用时间戳过滤日志更稳。）

### 验证

- 日志：`Finished loading SonarPlugin`，之后没有 `[ERR] [SonarPlugin]`。
- 配置文件：重新加载后再读一次，`SonarConfig.FateConfig.Jurisdiction` 里的值都是 `5`，`HuntConfig.Jurisdiction.*.S` 是 `1`。如果变回旧值，说明是在 Sonar 运行时改的，被覆盖了。
- 游戏里：`/sonar` 打开主窗口，狩猎怪不再出现；有大型 FATE 时聊天框出现播报，点地点链接会在地图上插旗。

---

## 4. 配置字段说明

- 范围枚举 `Sonar.Enums.SonarJurisdiction`：0 Default，1 None（不报），2 Instance，3 Zone，4 World（本服务器），**5 Datacenter（大区）**，6 Region，7 Audience，8 All。
- `SonarConfig.HuntConfig.Jurisdiction.<版本>.<B/A/S/SSMinion/SS>`：狩猎怪各等级的范围，全部设为 1。
- `SonarConfig.FateConfig.DefaultJurisdiction`：未单独设置的 FATE 用的范围，设为 1。
- `SonarConfig.FateConfig.Jurisdiction`：按 FATE ID 单独设置，这 33 个设为 5。
- `SendFateToChat`：哪些 FATE 发到聊天框（播报自带地图链接）。
- `EnableFateChatReports`、`EnableGameChatReports`：聊天播报总开关，设为 true。
- `SonarConfig.LogLevel`（`Sonar.Logging.SonarLogLevel`）：0 Verbose，1 Debug，2 Information，3 Warning（默认）。脚本设成了 1，但卫月自己的日志级别是 Information，**Sonar 的调试信息不会进 `dalamud.log`**，所以想恢复可以改回 3。
- 用户也可以用 `/sonarconfig` 手动改（Hunts 页、Fates 页），但同样要先改好，再重载 Sonar 存下来。

---

## 5. Sonar 原理与排查

- 原理：装了 Sonar 的玩家自动上报身边的狩猎怪和 FATE → Sonar 服务器（`api.ffxivsonar.com`，Cloudflare）汇总 → 转发给同大区的其他用户 → 本地按配置筛选后播报。
- 所以只有**大区里有装 Sonar 的人正好在附近**，才会有播报。国服用户少，半夜更少，几小时没有播报可能是正常的。
- 检查是否连着服务器（macOS）：`lsof -nP -a -p $(pgrep -f ffxiv_dx11.exe | head -1) -i TCP`，看有没有连到 `api.ffxivsonar.com` 的 IP 的 443 端口（`dig +short api.ffxivsonar.com` 可查 IP）。
- 用户在副本里时，野外 FATE 不会出现在身边，但大区内其他人的播报照样会收到。

---

## 6. 待办（用户说「下次再做」）：后台记录大型 FATE

**目的**：不用用户截图，AI 能在后台查到有没有收到大型 FATE 播报。
**做法**：一个卫月插件，(1) 监听聊天，把包含这 11 种 FATE 名字的消息连同地图链接的坐标写进文本文件；(2) 每 5 秒扫一遍 `FateManager.Fates`，记录当前地图出现的大型 FATE。

注意：
- **先问用户**：做成单独插件，还是放进某个已有插件？放进已有插件的好处是不用新登记；单独插件需要用户在 `/xlsettings` → 实验性 → 开发插件加载位置里登记一次。
- **Dalamud API 15 的聊天事件签名变了**：`IChatGui.ChatMessage` 现在是 `OnHandleableChatMessageDelegate(IHandleableChatMessage msg)`，用 `msg.LogKind`、`msg.Sender`、`msg.Message`（`SeString`）。旧签名 `(XivChatType, int, ref SeString, ref SeString, ref bool)` 编译不过。
- 地图链接：`message.Payloads.OfType<MapLinkPayload>()`，有 `PlaceName`、`XCoord`、`YCoord`。
- 附录 B 是之前写的草稿类（**已编译通过，但没在游戏里运行过**）。它依赖宿主插件的 `Service`（`DataManager`、`ChatGui`、`Framework`、`ClientState`、`Interface`、`Log`），做成独立插件时，需要换成自己插件注入的服务。

---

## 附录 A：`sonar_big_fates.py`（只能在 Sonar 关闭时运行）

```python
@@SONAR@@
```

## 附录 B：后台记录草稿 `FateWatch.cs`（未在游戏里运行过）

```csharp
@@FATEWATCH@@
```
