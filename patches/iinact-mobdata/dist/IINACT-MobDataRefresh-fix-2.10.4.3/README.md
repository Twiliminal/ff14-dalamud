# IINACT 卡死修复包（MobDataRefresh）— 2.10.4.3

> **先读 `AGENTS.md`**：那份是给 AI 的复核/复现指令（查日志 → 定位 → 改 → 编译 → 验证）。
> 这份是给人看的：这东西解决什么问题、怎么装、怎么回滚。

## 这个包解决什么

FFXIV 跑在 Mac + Wine（XIVLauncher-CN）下时，游戏会整段卡死 6~18 秒再恢复。
Dalamud 日志里对应这一行：

```
[HITCH] Long IINACT.FfxivActPluginWrapper::MobDataRefresh detected, 18371.1ms > 100ms
```

一次游戏会话内越来越久（5.9 → 8.8 → 17.8 → 18.4 秒），重开游戏归零，进副本后更容易出现。

**只有 IINACT 一个插件会造成这种量级的卡顿**，AutoCollect / GatherBuddyReborn / Artisan 这些
最大也就一两百毫秒，不是一个数量级。

## 为什么

`MobDataRefresh` 挂在 `IFramework.Update` 上，是**游戏主线程**。它每次刷新对 mob 数组里最多
200 个 actor 各调用一次 `SafeMemoryReader.dll` 的 `ReadMemory`，每个约 10,192 字节：

```csharp
for (var i = 1; i < mobArraySize; i++)                                   // 200 槽
    ReadMemory(mobDataOffsets[i], (nint)*(mobArrayAddress + i), combatantSize);
```

`SafeMemoryReader` 是 SEH 保护的进程内 `memcpy`（导入表里没有 `ReadProcessMemory`），读失败
返回 -1。在 Wine + Rosetta 下这条路径要穿过两层翻译，单次成本远高于原生 Windows；actor 释放后
指针变野，失败逐个累积，主线程就被摁住了。

原版还**忽略返回值**：读失败时会把上一轮遗留的缓冲当成新数据交给 CombatantManager。

## 改了什么

主线程只做一件极便宜的事——把已经拷到本地的 1600 字节指针表再快照一份；200 次实际读取全部
挪到本来就存在的扫描线程（`ScanMemory`）。

1. `MobDataRefresh` 不再调用 `ReadMemory`，只填快照。
2. 新增 `ScanMobArray()` 在扫描线程做逐 actor 读取，并**检查返回值**——失败就置零该槽位。
3. `refreshPending` 让「一次扫描」互斥，防止快照在读取途中被覆盖、信号量堆积。
4. `mobSnapshotDirty` 保证每帧的快速路径不重复读内存。
5. 补了 `Read64()` 返回 0 时的空指针解引用防护（原版会直接 `*null`）。

完整改动见 `MobDataRefresh.patch`。

## 装法

**前提：必须已经装过 IINACT 2.10.4.3**（国服分支 `MeowZWR/IINACT`）。版本不符不要硬装，
脚本会直接拒绝。

macOS / Linux：

```
cd IINACT-MobDataRefresh-fix-2.10.4.3
sh install.sh
```

Windows：

```
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

脚本会：校验 dll 的 sha256 → 找到 IINACT 安装目录 → 把原文件备份成
`IINACT.dll.bak-<时间戳>` → 替换。游戏开着也能装（用的是改名替换，不受文件占用影响）。

装完回游戏，在 Dalamud 插件列表里找到 **IINACT** 点「重新加载」。不用重启游戏，
但如果正在跑自动任务，最好等这一轮结束再重载。

## 怎么确认生效

看 `~/.xlcore_cn/logs/dalamud.log`，不应该再出现 `MobDataRefresh ... > 100ms` 的 HITCH 行。

## 回滚

```
sh restore.sh          # macOS / Linux
```

```
powershell -ExecutionPolicy Bypass -File .\restore.ps1   # Windows
```

## 注意

- 只替换 `IINACT.dll` 一个文件，同目录其他 dll 不动。
- **插件仓库一更新就会覆盖这个文件**，补丁会丢，需要重新装一遍。
- 其实不打补丁也行：练级期间直接在插件列表里禁用 IINACT，效果一样。
  ACT 的解析/悬浮窗才用它，自动练级那套插件都不依赖。
- 如果安装后 IINACT 起不来，直接 `restore.sh` 回滚，然后在插件列表里重装一次 IINACT 即可。

## 自己重新编译

```
git clone https://github.com/MeowZWR/IINACT.git
cd IINACT
git submodule update --init --recursive
git apply MobDataRefresh.patch
```

`EdgeTTS` 是独立 submodule，macOS 上要在 `EdgeTTS/EdgeTTS.csproj` 的 `<TargetFramework>`
下面加一行 `<EnableWindowsTargeting>true</EnableWindowsTargeting>`，否则报 `NETSDK1073`。

```
~/.dotnet/dotnet build IINACT/IINACT.csproj -c Release \
  -p:DalamudLibPath="$HOME/.xlcore_cn/dalamud-local/15.0.4.0-character-entry/" --nologo
```

产物在 `IINACT/bin/Release/win-x64/IINACT.dll`。
