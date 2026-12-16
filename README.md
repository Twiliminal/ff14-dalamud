# FF14 卫月（Dalamud）自用插件与工具

这是一个**公开维护**的仓库：所有我在 FF14 国服（Mac / Wine + XIVLauncher-CN / 卫月 15.x）上改动过的插件源码、补丁和配套工具都放在这里。目标有三条：

1. **版本可追溯** —— 每个插件有明确版本号（`Plugin.json` / `visland.json` 里的 `AssemblyVersion`），根目录 [CHANGELOG.md](CHANGELOG.md) 记录每个版本改了什么，对应 git tag。
2. **agent 可直接接手** —— [AGENTS.md](AGENTS.md) 写清了构建、部署、验证、版本号规则；AI agent 读完就能对比源码与已安装版本，继续修改。
3. **欢迎他人提交修改** —— 见下面「参与维护」。

## 目录

```
plugins/
  visland-island/     无人岛自动化（awgil/ffxiv_visland 的改动分支）
    ├ MODIFICATIONS.md  相对上游的全部改动清单
    └ UPSTREAM.md       上游基线 commit、如何合并上游更新
  auto-collect/       一键练级 / 一键采集插件（自研，/ac、/level）
tools/
  gamesheet-dumper/   游戏表（Excel）与结构体字段导出工具，用来查无人岛流程、FATE、物品 id 等
  routes/             无人岛采集路线抓取 / 翻译 / 去重脚本，以及生成的路线数据
  sync/               本机同步：对比仓库版本与已装版本，--apply 自动编译部署
  issue-report/       一键收集排查报告（版本 + 日志摘要），贴到 Issue 用
patches/
  iinact-mobdata/     IINACT 主线程卡死修复（MobDataRefresh），含补丁与安装/回滚脚本
  sonar/              Sonar 配置补丁脚本（大型 FATE 全服播报）
  visland-templates/  早期无人岛路线模板、生成脚本、完整改动快照补丁
  fate-watch-draft/   FATE 记录模块草稿（未合入插件）
archive/fixes-and-audits/  2026-10 起的补丁、审计报告、教程与配置模板
tools/archive-import/       把本地工作目录按白名单导入 archive/ 的脚本
refs/                 第三方 wiki / 仓库的只读副本（不入库）
_backup/              旧版 dll 备份（不入库）
```

## 当前版本

| 插件 | 版本 | 说明 |
|---|---|---|
| Visland（无人岛） | `0.0.0.161` | 中文界面、全局 vnavmesh 寻路、内置 60 条无人岛路线、开拓向导（半自动推进前期流程） |
| AutoCollect | `1.7.5` | 一键练级（采矿/园艺/钓鱼/生产）、宇宙探索、装备补全、自动换职业、卡死自救 |

> 已安装位置：`~/.xlcore_cn/devPlugins/<Name>/<版本>/<Name>.dll`，在游戏内 `/xlsettings` 的「开发插件加载位置」登记。

## 构建

需要 .NET 10 SDK（`~/.dotnet`）与卫月库文件：

```bash
export DALAMUD=$HOME/.xlcore_cn/dalamud-local/15.0.4.0-character-entry/

# 无人岛插件
cd plugins/visland-island/ffxiv_visland
~/.dotnet/dotnet build visland.csproj -c Release -p:DalamudLibPath="$DALAMUD/"

# 一键练级插件
cd plugins/auto-collect
~/.dotnet/dotnet build AutoCollect.csproj -c Release -p:DalamudLibPath="$DALAMUD/"
```

部署到卫月（游戏运行中会自动重载）：

```bash
cp plugins/visland-island/ffxiv_visland/bin/Release/visland.{dll,json,deps.json} \
   ~/.xlcore_cn/devPlugins/visland/0.0.0.160/
cp plugins/auto-collect/bin/Release/AutoCollect.{dll,json,deps.json} \
   ~/.xlcore_cn/devPlugins/AutoCollect/1.7.5/
```

## 同步 / 升级到本机

```bash
git pull --ff-only
python3 tools/sync/sync_local.py --apply
```

对比 csproj 的 `<Version>` 与 `~/.xlcore_cn/devPlugins` 里已装的 json 版本；有新版本就编译并部署，卫月会自动重载。只检查不加 `--apply`。

## 参与维护

- **发现问题**：开 issue，写清插件、版本、复现步骤。推荐先跑 `python3 tools/issue-report/collect.py --plugin <插件> --problem "..."`，把输出贴进去（含版本、环境、日志摘要）。
- **提交修改**：fork → 改代码 → 按 [AGENTS.md](AGENTS.md) 的规则更新版本号和 CHANGELOG → 提 PR。PR 里请说明改动目的、测试方式（进游戏验证了什么、哪些没验证）。
- **合并上游**：Visland 是 [awgil/ffxiv_visland](https://github.com/awgil/ffxiv_visland) 的改动分支。合并上游前先读 `UPSTREAM.md`，我们的改动集中在 `Gathering/IslandGuide.cs`、`Gathering/GatherRouteDB.cs`、界面字符串，冲突处理见该文档。

## 免责

本仓库仅个人使用与学习，涉及的游戏自动化行为请自行遵守 Square Enix 与盛趣的用户协议。仓库内容与 Square Enix 无关。
