# AutoCollect — 一键练级 / 一键采集

自研卫月插件（Dalamud API 15，国服）。命令：

| 命令 | 作用 |
|---|---|
| `/ac`、`/autocollect` | 打开主窗口（采集 / 练级） |
| `/level`、`/craftlevel` | 直接打开「一键练级」标签页 |

## 功能

- **一键练级**：采矿 / 园艺 / 钓鱼 / 生产职业，10 级起全部走「宇宙探索」，练满自动切下一个职业。
- **宇宙工具自动升级**：按当前等级升级研明威宇宙工具。
- **装备补全**：先免费穿背包 / 兵装库里更好的。生产职业平时不买装备——同一职业同一级在聊天里连续「制作失败」2 次才出门从 NPC 买一趟；采集 / 钓鱼在获得力、鉴别力不够时照买。宇宙探索里不买（GBR 出不去），出图后再补。
- **非必要不购买**：关掉「自动买装备」= 只穿不买，仍会把背包 / 兵装库里更好的穿上。
- **固定采集**：指定物品循环采集。
- **卡死自救**：移动卡住时跳 / 重置。
- **依赖插件**：缺依赖会提示并可一键启用（`DepInstaller`）。

## 源码结构

| 文件 | 说明 |
|---|---|
| `Plugin.cs` | 入口、窗口、命令、标签页 |
| `GatherLeveling.cs` / `CraftLeveling.cs` / `CosmicLeveling.cs` | 采集 / 生产 / 宇宙探索练级主循环 |
| `JobRotator.cs` / `LevelingPlan.cs` | 职业轮换与计划 |
| `CosmicTool.cs` / `CosmicRepair.cs` | 宇宙工具升级与修理 |
| `PlayerGear.cs` / `GbrVendor.cs` / `GbrRepair.cs` | 装备获取、商店、修理 |
| `GbrBridge.cs` | 与 GBR（宇宙探索自动化）的 IPC 桥接 |
| `Unstuck.cs` | 卡死自救 |
| `DepInstaller.cs` | 依赖插件检测与启用 |
| `ArtisanAuto.cs` | Artisan 联动（制作） |
| `GatherChance.cs` | 采集概率 / 判断 |
| `AutoCollectConfig.cs` | 配置 |

## 构建

```bash
export DALAMUD=$HOME/.xlcore_cn/dalamud-local/15.0.4.0-character-entry/
~/.dotnet/dotnet build AutoCollect.csproj -c Release -p:DalamudLibPath="$DALAMUD/"
```

版本号在 `AutoCollect.csproj` 的 `<Version>`，构建会写进 `AutoCollect.json` 的 `AssemblyVersion`。
当前安装：`~/.xlcore_cn/devPlugins/AutoCollect/0.0.1/`（目录名是首次登记时的，版本以 json 为准）。
