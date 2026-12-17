# Visland 相对上游的全部改动

上游：[awgil/ffxiv_visland](https://github.com/awgil/ffxiv_visland)
基线：commit `49b1b3e`（2026-11-15，分支 master）
本分支版本：`0.0.0.161`

改动原则：**能放新文件就放新文件**，上游文件只做最小插入，方便合并上游。

## 新增文件

| 文件 | 作用 |
|---|---|
| `ffxiv_visland/Gathering/IslandGuide.cs` | 无人岛「开拓向导」：读当前开拓目标 → 算缺口素材 → vnavmesh 采集 → 带路到 NPC / 建造管理板 → 交互。含建筑变化检测、卡住自救、路径可达性校验、NPC 与建造点坐标表、采集点↔产出物映射 |
| `ffxiv_visland/Gathering/Data/IslandNodes.json` | 269 个无人岛采集点（坐标 + 游戏内对象名），由 `tools/routes` 从官方 wiki 路线生成 |
| `ffxiv_visland/Gathering/Data/IslandRoutes.json` | 60 条无人岛采集路线（官方 wiki 中文 33 + 英文 27，坐标去重） |

## 修改的上游文件

| 文件 | 改动 |
|---|---|
| `visland.csproj` | 嵌入两个数据文件为资源（`IslandRoutes.json`、`IslandNodes.json`） |
| `Plugin.cs` | 创建 / 释放 `IslandGuide`；新增 `/visland guide`（含 `stop`）；命令帮助文本汉化；首次加载导入内置路线 |
| `Gathering/GatherRouteDB.cs` | 新增 `ForceNavmesh`（默认 true）、`BundledIslandRoutesVersion`、`IslandGuideRunning` 三个配置项，并实现 `ImportBundledIslandRoutes()`；`Movement` / `InteractionType` 加中文 `Description` |
| `Gathering/GatherRouteExec.cs` | `Pathfind` 生效条件加上 `|| RouteDB.ForceNavmesh`（两处），使旧路线也走 vnavmesh |
| `Gathering/GatherWindow.cs` | 新增「开拓向导」标签页；设置页新增寻路开关、内置路线导入按钮、重建寻路地图按钮；界面字符串汉化 |
| `Farm/` `Pasture/` `Granary/` `Workshop/` `Export/` `Helpers/` `CollectStrategy.cs` | 仅界面字符串汉化（约 190 处），无逻辑改动 |

## 与汉化相关的约束

- 只改界面**显示文本**，带 `##` / `###` 的 ImGui id 一律保持原样（否则已保存的配置绑定会失效）。
- 日志、异常消息、配置读写用的字段名**不做替换**（`Service.Log`、`throw`、`j["..."]` 等位置已跳过）。
- `Movement` / `InteractionType` 的中文来自 `[Description]` 特性，`UICombo.Enum` 会优先显示它；序列化仍用枚举名，旧配置兼容。

## 合并上游更新

见 [UPSTREAM.md](UPSTREAM.md)。最容易冲突的是 `GatherWindow.cs`（汉化最密集）和 `GatherRouteDB.cs`（新增配置项）。
