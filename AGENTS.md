# 给 AI agent 的说明

本仓库由个人维护，任何 agent 接手前请按顺序读完本节。

## 1. 先对比，再动手

```bash
git log --oneline -20            # 最近改了什么
git tag --sort=-creatordate | head   # 有哪些发布版本
cat CHANGELOG.md                 # 每个版本的内容
```

修改前务必确认：**源码版本 ≥ 已安装版本**。已安装版本看
`~/.xlcore_cn/devPlugins/<Name>/<ver>/<Name>.json`，或游戏内 `/xlplugins`。

如果源码版本低于已安装版本，说明有人直接改了 dll 或从别处更新过，先在仓库里补记录或问清楚，不要直接覆盖。

## 2. 构建与部署

- 编译：见根目录 `README.md`。
- 部署：把 `bin/Release/` 下的 `<Name>.dll/.json/.deps.json` 覆盖到 `~/.xlcore_cn/devPlugins/<Name>/<ver>/`。
- **不要在游戏运行时编辑 `~/.xlcore_cn/dalamudConfig.json`**（卫月退出时会覆盖）。登记新插件请让用户在游戏内 `/xlsettings` 添加路径。
- **不要要求用户退出游戏**：卫月检测到 dll 变化会自动重载。只有新增插件（未登记过）才需要用户操作一次。

## 3. 版本号规则

- `AssemblyVersion` 为四段式，本仓库沿用 `0.0.0.N`（Visland）与 `x.y.z`（AutoCollect）。
- **每次会让用户感知的行为变化，版本号 +1**（Visland 递增最后一段，AutoCollect 递增 patch 位）。
- 同时更新：
  1. `Plugin.json`（AutoCollect）或 csproj 的 `<Version>`（构建会写进 `visland.json`）；
  2. 根目录 `CHANGELOG.md`（日期 + 版本 + 改了什么 + 是否已验证）；
  3. 部署目录名（`devPlugins/<Name>/<ver>/`）；
  4. git tag：`visland-v<ver>` / `autocollect-v<ver>`。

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

## 6. 已知坑

- vnavmesh 的地形缓存**不包含玩家后来建造的建筑**。造房子后必须触发一次重建：`IslandGuide` 会自动检测建筑哈希变化并重建。
- 无人岛采集点有高度差，远处看到的点在悬崖上，地面走不上去。`IslandGuide.MoveTo` 会先算路径并校验终点，别把这项检查去掉。
- 主线插件 Questionable 的「ESC 取消任务」会在关窗口时误停自动化，让用户在 `/qst config → 界面` 里关掉。
- IINACT 的 `MobDataRefresh` 主线程读取在 Wine 下会卡死，见 `patches/iinact-mobdata/`。插件仓库更新会覆盖修复，需要重打。

## 7. 提交

- commit 信息用中文，第一行说明改了什么插件、什么问题。
- **不要提交** `bin/`、`obj/`、`refs/`、`_backup/`、`.DS_Store`、大型导出数据（已在 `.gitignore`）。
- 涉及游戏行为的改动，在 PR/commit 里写清验证方式与残留风险。
