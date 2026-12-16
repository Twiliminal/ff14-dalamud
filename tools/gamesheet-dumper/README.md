# 游戏数据导出工具

读本机国服客户端数据（`~/ff14/game/sqpack`），导出 Excel 工作表与内存结构体字段。做无人岛 / FATE 等功能时用来核对游戏数据。

需要 .NET 10 SDK 与卫月库里的 `Lumina.dll`、`Lumina.Excel.dll`、`FFXIVClientStructs.dll`（路径见 csproj）。

## mjidump — 工作表导出

```bash
~/.dotnet/dotnet build -c Release
R="$HOME/.dotnet/dotnet bin/Release/net10.0/mjidump.dll $HOME/ff14/game/sqpack"

$R MJIProgress MJIRank MJIItemPouch      # 导出整张表
$R items 37551 37700                     # 导出物品 id 区间的中文名
$R npcs 1055                             # 导出某地图的 NPC / 交互物坐标（1055 = 无人岛）
$R eobj 2013171 2013172                  # 导出交互物名称
```

已导出的结果：`dump1.txt`（无人岛开拓流程 43 步 + 等级表）、`dump2.txt`（物品袋 / 采集点 / 配方）、`items.txt`、`oids.txt`、`mounts.txt`。

**注意**：`fate.txt`（约 3 MB，全 FATE 表）不入库，需要时重新导出。

## refl — 结构体字段导出

```bash
~/.dotnet/dotnet build -c Release
~/.dotnet/dotnet bin/Release/net10.0/refl.dll \
  "$HOME/.xlcore_cn/dalamud-local/15.0.4.0-character-entry/FFXIVClientStructs.dll" \
  FFXIVClientStructs.FFXIV.Client.Game.MJI.MJIManager
```

输出每个字段的偏移与类型，用来确认游戏内存结构（例如 `IslandState.CurrentProgress` 是当前开拓步骤、`CurrentRank` 是开拓等级）。

## mlc — 独立小工具

`mlc/` 下是另一个小型导出程序，用途见其 `Program.cs`。
