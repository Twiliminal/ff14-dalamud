# IINACT 2.10.4.3

[下载安装包](https://github.com/Twiliminal/ff14-dalamud/releases/download/iinact-v2.10.4.3-overlayfix1/IINACT-2.10.4.3-overlayfix1.zip) · [源码与校验值](https://github.com/Twiliminal/ff14-dalamud/releases/tag/iinact-v2.10.4.3-overlayfix1) · [更新记录](../../CHANGELOG.md)

国服卫月 API 15。包含主线程读取、读条朝向和统计刷新修复。

- **首次安装**　解压整个 ZIP，在 `/xlsettings` 中添加开发插件 `IINACT.dll`，再到 `/xlplugins` 启用。
- **已装 2.10.4.3**　脱战后停用 IINACT，在 Mac 上运行 `install.command`，再启用。需要回滚时停用插件，运行 `restore.command`。
- **手动更新**　备份并替换 `IINACT.dll` 和 `OverlayPlugin.Core.dll`，保留配置和其他依赖。不要覆盖其他版本。

## 国服读条与统计刷新

适用于 [MeowZWR/IINACT v2.10.4.3](https://github.com/MeowZWR/IINACT/tree/9ebe78da1bbd02546e167d32f85a5a635931386b)。日志出现 `LineActorCastExtra` 的 `Single` 转 `UInt16` 异常时，国服读条的 263 行会丢失。补丁按原始比特取低 16 位，同时兼容原有的 UInt16 字段。

统计刷新采用原子互斥，计时器线程直接计算小队数据。进行中的战斗仍按用户配置刷新。结束后复用同一场的结果，继续按原间隔发送 `CombatData`。开战、换场、最后敌对时间、标题或排序变化会使缓存失效。其他延迟到达的修正最多等 15 秒。超时告警保留，便于继续排查。

在含子模块的上游源码根目录执行。按本机位置指定补丁路径及带末尾斜线的卫月引用目录。

```bash
patchfile="$HOME/ff14-dev/patches/iinact-mobdata/OverlayPluginCore-0.19.113.1.patch"
git apply --check "$patchfile" && git apply "$patchfile" &&
"$HOME/.dotnet/dotnet" build OverlayPlugin.Core/OverlayPlugin.Core.csproj -c Release \
  -p:DalamudLibPath="$HOME/.xlcore_cn/dalamud-local/15.0.4.0-character-entry/" \
  -p:IncludeSourceRevisionInInformationalVersion=false
```

单独编译此补丁时，产物位于 `OverlayPlugin.Core/bin/Release/win-x64/`。文件版本为 `0.19.113.1`，程序集引用保持 `0.19.113.0`。

验证时检查新战斗日志中的 `263|` 记录、悬浮窗统计刷新和卫月日志中的 `MiniParseEventSource` 超时。仓库更新 IINACT 时可能覆盖补丁，跨版本须先核对上游实现。

## 主线程读取 MobDataRefresh

### 症状

游戏在 Wine + DXMT 下整段卡死，画面停住 6~18 秒后恢复。Dalamud 日志里对应的记录是：

```
[HITCH] Long IINACT.FfxivActPluginWrapper::MobDataRefresh detected, 18371.1ms > 100ms
```

一次游戏会话内会逐步恶化（5.9s → 8.8s → 17.8s → 18.4s），重开游戏后归零。

### 原因

`MobDataRefresh` 订阅在 `IFramework.Update` 上，也就是**游戏主线程**。它每次刷新会对 mob
数组里最多 200 个 actor 各调用一次 `SafeMemoryReader.dll` 的 `ReadMemory`，每个约 10 KB：

```csharp
for (var i = 1; i < mobArraySize; i++)          // mobArraySize = 200
    ReadMemory(mobDataOffsets[i], (nint)(void*)*(mobArrayAddress + i), combatantSize);  // combatantSize ≈ 10192
```

`SafeMemoryReader` 是微软 SEH 保护的进程内 `memcpy`（导入表里没有 `ReadProcessMemory`），
读失败返回 -1。在 Wine + Rosetta 下这条路径要穿过两层翻译，单个 actor 的读取成本远高于
原生 Windows；actor 释放后指针变野，逐个失败累积起来，主线程就被摁住了。

原版还**忽略返回值**：读失败时会把上一轮遗留的缓冲当成新数据交给 CombatantManager，
等于把过期数据当成当前副本。

### 改了什么

主线程只做一件极便宜的事——把已经拷到本地的 1600 字节指针表再快照一份；
200 次实际读取全部挪到本来就存在的 `scanThread`（`ScanMemory`）上执行。

改动点（`IINACT/FfxivActPluginWrapper.cs`）：

1. `MobDataRefresh` 不再调用 `ReadMemory`，只填 `mobPointerSnapshot` 后 `Release`。
2. 新增 `ScanMobArray()`，在扫描线程上做逐 actor 读取，并且**检查返回值**——读失败就把该
   槽位置零（当作 actor 不存在），不再拿旧缓冲冒充新数据。
3. 用 `refreshPending` 把「一次扫描」做成互斥：扫描没跑完时主线程不再发布新快照，既不会
   在阅读途中被覆盖，也不会让信号量堆积。
4. `mobSnapshotDirty` 保证快速路径（每帧那次）只是让 CombatantManager 拿旧指针重算，
   不重复读内存——否则后台读取量会比原来多一个数量级。
5. 顺手补了 `Read64()` 返回 0 时的空指针解引用防护（原版会直接 `*null`）。

游戏主线程上现在只剩一次 1600 字节的托管数组拷贝。已在本机验证：装上后连续观察（含 9 小时 53 分钟一轮）未再出现 `MobDataRefresh` 卡顿告警（见 CHANGELOG 2026-12-17）。

[首版补丁](https://github.com/Twiliminal/ff14-dalamud/releases/tag/iinact-v2.10.4.3-mobdatafix) 仅包含主线程修复。新版安装包已包含这项修改。
