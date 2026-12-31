# Mac 国服 FF14 卫月与登录器

本仓库主要面向 Mac 上的国服 FF14，提供卫月（Dalamud）、登录器（XIVLauncherCN）和插件的更新与修复。

[Mac 登录器与卫月](macos/) · [IINACT 下载](https://github.com/Twiliminal/ff14-dalamud/releases/tag/iinact-v2.10.4.3-overlayfix1) · [更新记录](CHANGELOG.md) · [维护说明](AGENTS.md)

## 目录

```
macos/                国服登录器、Wine、卫月补丁与版本检查
plugins/
  visland-island/     无人岛自动化（awgil/ffxiv_visland 的改动分支）
    ├ MODIFICATIONS.md  相对上游的全部改动清单
    └ UPSTREAM.md       上游基线 commit、如何合并上游更新
  auto-level/         一键练级 / 固定采集插件（自研，/al、/level，原名 AutoCollect）
tools/
  gamesheet-dumper/   游戏表（Excel）与结构体字段导出工具，用来查无人岛流程、FATE、物品 id 等
  routes/             无人岛采集路线抓取 / 翻译 / 去重脚本，以及生成的路线数据
  sync/               本机同步：对比仓库版本与已装版本，--apply 自动编译部署
  issue-report/       一键收集排查报告（版本 + 日志摘要），贴到 Issue 用
patches/
  bocchi-camp-patrol/ 新月岛活动、自动选点与组队刷金币
  qst-priority/       QST 新接任务置顶、接续、调查员预设和片尾保护
  mac-nav-boss/       MappingTheRealm 导航检查和国服 BossMod 补丁
  mtr-mac/            MappingTheRealm 2.0.0.6 导航补丁
  mac-compat/         BOCCHI、ICE 描边和 GlamourLog 来源筛选
  iinact-mobdata/     IINACT 主线程读取、国服读条与统计刷新补丁，含安装和回滚说明
  sonar-mac/          Sonar 15.758.0.0 启动补丁
  sonar/              Sonar 配置补丁脚本（大型 FATE 全服播报）
  visland-templates/  早期无人岛路线模板、生成脚本、完整改动快照补丁
  fate-watch-draft/   FATE 记录模块草稿（未合入插件）
archive/fixes-and-audits/  2026-10 起的补丁、审计报告、教程与配置模板
tools/archive-import/       把本地工作目录按白名单导入 archive/ 的脚本
refs/                 第三方 wiki / 仓库的只读副本（不入库）
_backup/              旧版 dll 备份（不入库）
```

## 当前版本

| 组件 | 版本 | 说明 |
|---|---|---|
| [XIVLauncherCN](macos/launcher/) | `1.1.2.6` | 国服 V3 差分更新、隐藏窗口渲染修复、[日志隔离](macos/launcher/OutputGuard/)、[扫码节能](macos/launcher/QrIdle/) |
| [Mac Wine](macos/wine/FlushBarrier/) | `1.0.0` | 避免 Wine 10.0 在 Rosetta 下读取线程状态时卡死 |
| [卫月](macos/) | `15.0.4.0` 补丁 | 更新通道、进入角色后加载插件。仅用于对应版本 |
| [卫月启动防卡](macos/dalamud/HookLog/) | `1.0.0` | 仅适用于 15.0.4.0 CharacterEntry。避免插件初始化时持锁扫描 Wine 模块 |
| [IINACT](patches/iinact-mobdata/) | `2.10.4.3` | [下载安装包](https://github.com/Twiliminal/ff14-dalamud/releases/download/iinact-v2.10.4.3-overlayfix1/IINACT-2.10.4.3-overlayfix1.zip) · 主线程卡死、国服读条和统计刷新修复 |
| [BOCCHI 营地巡逻](patches/bocchi-camp-patrol/) | `0.6.2` | 适配 BOCCHI 5.1.0.2 和 MappingTheRealm 2.0.0.2、2.0.0.5、2.0.0.6。自动选点、跟队集火、CE 优先、纯金币、到期重进、魔法罐计时和北征寻宝脱困 |
| [QstPriority](patches/qst-priority/) | `1.0.3` | 国服 QST 15.756.3.6410 新接任务置顶和接续，含片尾保护 0.1.2 |
| [Sonar Mac](patches/sonar-mac/) | `1.0.0` | 缩短 Sonar 15.758.0.0 在 Wine 下首次建立搜索索引的等待 |
| [MTR Mac 导航](patches/mtr-mac/) | `1.0.0` | 针对 2.0.0.6 的北岛落差寻路与副本 1345 建图修复 |
| [MappingTheRealm 与 BossMod](patches/mac-nav-boss/) | `1.0.4` | 新月岛启动顺序和离线寻路检查，国服 BossMod 7.5.8.7 圆盘贴顶、提示下移、雷达尺寸恢复和 Mac 描边修复 |
| [Mac 国服插件兼容补丁](patches/mac-compat/) | `1.0.0` | 修复 BOCCHI 和 ICE 描边及 GlamourLog 副本来源筛选 |
| Visland（无人岛） | `0.0.0.161` | 中文界面、全局 vnavmesh 寻路、内置 60 条无人岛路线、开拓向导（半自动推进前期流程） |
| [AutoLevel](plugins/auto-level/) | `1.11.4` | 驯兽师满级接续青魔、跨图找适级 FATE、空档打怪、倒地返回与补装、陆行鸟和修理、CBT 与 BossMod 联动、采集生产和宇宙探索（原名 AutoCollect） |

> Visland 和 AutoLevel 装在本机已登记的开发插件目录（`~/.xlcore_cn/devPlugins/visland/0.0.0.154/`、`~/.xlcore_cn/devPlugins/AutoLevel/1.9.0/`；目录名是首次登记时的，版本以同目录 `<Name>.json` 的 `AssemblyVersion` 为准），在游戏内 `/xlsettings` 的「开发插件加载位置」登记。

## 构建

需要 .NET 10 SDK（`~/.dotnet`）与卫月库文件：

```bash
export DALAMUD=$HOME/.xlcore_cn/dalamud-local/15.0.4.0-character-entry/

# 无人岛插件
cd plugins/visland-island/ffxiv_visland
~/.dotnet/dotnet build visland.csproj -c Release -p:DalamudLibPath="$DALAMUD/"

# 一键练级插件
cd plugins/auto-level
~/.dotnet/dotnet build AutoLevel.csproj -c Release -p:DalamudLibPath="$DALAMUD/"
```

部署到卫月（游戏运行中会自动重载）：

```bash
# 覆盖到已登记的目录（目录名不是版本号，别新建目录）
cp plugins/visland-island/ffxiv_visland/bin/Release/visland.{dll,json,deps.json} \
   ~/.xlcore_cn/devPlugins/visland/0.0.0.154/
cp plugins/auto-level/bin/Release/AutoLevel.{dll,json,deps.json} \
   ~/.xlcore_cn/devPlugins/AutoLevel/1.9.0/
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
