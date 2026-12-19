# 给 AI agent 的说明

本仓库由个人维护，任何 agent 接手前请按顺序读完本节。

## 1. 先对比，再动手

```bash
git log --oneline -20            # 最近改了什么
git tag --sort=-creatordate | head   # 有哪些发布版本
cat CHANGELOG.md                 # 每个版本的内容
```

修改前务必确认：**源码版本 ≥ 已安装版本**。一条命令对比：

```bash
python3 tools/sync/sync_local.py     # 打印 仓库版本 vs 本地已装版本；过期返回 1
```

如果源码版本低于已安装版本，说明有人直接改了 dll 或从别处更新过，先在仓库里补记录或问清楚，不要直接覆盖。

### 把新版本同步到本地（升级 / 安装）

```bash
git pull --ff-only
python3 tools/sync/sync_local.py --apply   # 过期就自动编译并部署到 ~/.xlcore_cn/devPlugins
```

- 工具会读各插件 csproj 的 `<Version>` 对比已装 json 的 `AssemblyVersion`，有新版本才构建。
- 构建用本机 `~/.dotnet/dotnet`，卫月库自动找 `~/.xlcore_cn/dalamud-local/*/Dalamud.dll`。
- 覆盖到已登记的那个目录（目录名可能是旧版本号），卫月检测到变化会自动重载；**不要让用户退游戏**。
- 本地比仓库新时不会覆盖，会提示——先查清来源。

## 2. 构建与部署

- 编译：见根目录 `README.md`。
- 部署：把 `bin/Release/` 下的 `<Name>.dll/.json/.deps.json` 覆盖到 `~/.xlcore_cn/devPlugins/<Name>/<ver>/`。
- **不要在游戏运行时编辑 `~/.xlcore_cn/dalamudConfig.json`**（卫月退出时会覆盖）。登记新插件请让用户在游戏内 `/xlsettings` 添加路径。
- **不要要求用户退出游戏**：卫月检测到 dll 变化会自动重载。只有新增插件（未登记过）才需要用户操作一次。

## 3. 版本号规则

- `AssemblyVersion` 为四段式，本仓库沿用 `0.0.0.N`（Visland）与 `x.y.z`（AutoLevel）。
- Visland 有用户可感知的行为变化时递增最后一段。
- AutoLevel（原 AutoCollect）独立小修递增第三位。积累多次修复或集中更新功能时，升第二位，第三位归零。同一批调试合并为一次发布，只留一条变更记录和一个版本标签。
- 同时更新：
  1. csproj 的 `<Version>`（构建会写进 `<AssemblyName>.json` 的 `AssemblyVersion`，两个插件都是）；
  2. 根目录 `CHANGELOG.md`（日期 + 版本 + 改了什么 + 是否已验证）；
  3. 部署到已登记目录（`tools/sync/sync_local.py --apply` 会找 `devPlugins/<Name>/*/<Name>.json` 覆盖；目录名是首次登记时的，不随版本改）；
  4. git tag：`visland-v<ver>` / `autolevel-v<ver>`（1.9.0 之前的历史标签为 `autocollect-v<ver>`）。

## 4. CHANGELOG 写法

```
## 2026-12-16 · visland 0.0.0.160
- 修复：角色被建筑挡住时反复撞墙。改为先校验寻路终点，去不了就跳过。
- 未验证：山洞调查点的坐标。
```

**必须区分「已验证」和「未验证」**。只做编译检查的，写「仅编译通过，未进游戏验证」。

## 5. 代码约定

- Visland 的改动尽量**集中**，便于合并上游：新功能放新文件（如 `Gathering/IslandGuide.cs`），上游文件只做最小插入。改过的地方记进 `plugins/visland-island/MODIFICATIONS.md`。
- 界面文字用中文，但**不要动 ImGui 的 `##`/`###` id 部分**，动了会丢配置绑定。
- 配置字段只增不改名；旧字段读取时给默认值，保证老配置文件还能用。
- 无人岛相关常量（NPC 坐标、关键物品、采集点）都写在 `IslandGuide.cs` 顶部，改之前先用 `tools/gamesheet-dumper` 核对游戏数据。

## 5.1 防回归约定（AutoLevel / 设限特职练级）

过去反复出现的故障集中在同一类写法，改 `plugins/auto-level/LimitedJobs/` 时必须遵守：

- **瞬时状态不能直接 `Stop` 整轮会话。** `Combat`、`Diving`、`Busy`、传送延迟等游戏标记会抖动。先区分「瞬时中断」（挂起本次动作、保留会话，等稳定后重新判断）和「终止条件」（手动停止、切角色/职业、排本、倒地且未开返回、其他插件接管寻路）。新增 `Stop(...)` 前先问：这个状态 2 秒后会不会自己消失？
- **多步外部流程要显式建模阶段。** 例如修理分 `Navigate` / `Pay` / `Done`（见 `FieldRepair.Phase`）：导航阶段可取消后重来；已请求付款阶段只能继续确认或收尾，不能重新下单；已完成阶段只关闭窗口。有副作用的步骤（付款、点确认框、下单）必须有「不重复执行」的守卫。
- **不接管别人的导航和确认框。** 只停止自己发起的导航（`ReferenceEquals` 校验所有权），只确认自己发起且金额/文案校验通过的弹窗。
- **错误文本区分具体条件**（超时未上岸 / 换装失败 / 未成交重买 各写各的），不要合并成一条让人猜的提示。
- **测试断言写用户可见结果**：会话是否存活、是否重复付款、是否重新获得经验、是否回到练级；不要只断言当前实现的动作序列。DEVLOG 里的时间线必须回放成 `World` 用例（参考 `tools/limited-job-tests/SupplyResumeTests.cs`）。
- **反射其他插件的私有成员前先检查存在性**，失败要返回可读原因而不是抛异常；调用 GBR / CBT / BossMod / vnavmesh 的代码只做委托，不复制它们的逻辑。
- 改动前先读 `plugins/auto-level/DEVLOG.md` 最新一条；改动后写一条新记录（现象、时间线、根因、验证方式、残留风险）。

## 6. 已知坑

- vnavmesh 的地形缓存**不包含玩家后来建造的建筑**。造房子后必须触发一次重建：`IslandGuide` 会自动检测建筑哈希变化并重建。
- 无人岛采集点有高度差，远处看到的点在悬崖上，地面走不上去。`IslandGuide.MoveTo` 会先算路径并校验终点，别把这项检查去掉。
- 主线插件 Questionable 的「ESC 取消任务」会在关窗口时误停自动化，让用户在 `/qst config → 界面` 里关掉。
- IINACT 的 `MobDataRefresh` 主线程读取在 Wine 下会卡死，见 `patches/iinact-mobdata/`。插件仓库更新会覆盖修复，需要重打。

## 7. 提交

- 提交和 Release 标题只写组件名与版本号。修复内容、测试时长、次数和验证结论写入正文或 CHANGELOG。
- **不要提交** `bin/`、`obj/`、`refs/`、`_backup/`、`.DS_Store`、大型导出数据（已在 `.gitignore`）。
- 涉及游戏行为的改动，在 PR/commit 里写清验证方式与残留风险。

## 8. 排查问题（接到「出 bug 了 / 帮我装」类指令时）

1. **确认版本**：`python3 tools/sync/sync_local.py`；再看 `~/.xlcore_cn/logs/dalamud.log` 里 `Loading dev plugin <name>` 与 `Finished loading <name>`，确认装的是哪个版本、加载成功没有。
2. **看日志**：日志在 `~/.xlcore_cn/logs/dalamud.log`（可用 `/xllog` 看实时）。搜 `[ERR]` / `Exception` / `HITCH` 和插件名。
   - `[HITCH] ... > 100ms` 是主线程卡顿，常见根因是 IINACT（见 `patches/iinact-mobdata/`）。
   - 卫月的 `[ERR]` 里如果提到某插件接口不匹配，通常是版本旧了，查该插件的上游发布。
3. **看配置**：`~/.xlcore_cn/pluginConfigs/<插件名>.json`（Visland 是 `visland.json` 的 `Payload["visland.Gathering.GatherRouteDB"]`）。配置损坏会表现为插件行为异常。
4. **代码定位**：`plugins/visland-island/MODIFICATIONS.md` 列了相对上游的改动点；`IslandGuide.cs` 顶部是所有坐标/关键物品常量。
5. **常见问题**（先查这些再怀疑代码）：
   - 卫月显示列表有插件但没启动 → 用户没启用（`/xlplugins` 开关）。
   - 采集路线被建筑挡住 → vnavmesh 地图过期，向导会自动重建；手动重建按钮在「开拓向导」页。
   - 对话不进 / 选错选项 → 检查 `/npctalk` 设置与 Questionable 的 ESC 选项。
   - 装完没生效 → 看日志确认新 dll 被加载，必要时让用户在 `/xlplugins` 重载一次（不用退游戏）。
6. **反馈回仓库**：修复后按第 3 节升版本、写 CHANGELOG、commit、push、打 tag。
   如果是别人（用户）报告的问题、一时修不了：运行 `python3 tools/issue-report/collect.py --plugin <插件> --problem "<问题>"`，把输出整理成 Issue 提交（或让用户贴到 https://github.com/Twiliminal/ff14-dalamud/issues/new ）。报告里包含版本、环境、相关日志，足够后续接手的人复现。
