# IINACT 卡死修复（MobDataRefresh）

## 症状

游戏在 Wine + DXMT 下整段卡死，画面停住 6~18 秒后恢复。Dalamud 日志里对应的记录是：

```
[HITCH] Long IINACT.FfxivActPluginWrapper::MobDataRefresh detected, 18371.1ms > 100ms
```

一次游戏会话内会逐步恶化（5.9s → 8.8s → 17.8s → 18.4s），重开游戏后归零。

## 原因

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

## 改了什么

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

游戏主线程上现在只剩一次 1600 字节的托管数组拷贝，HITCH 应该消失。

## 装法（务必在自然中断时做）

**不要在一键练级运行中替换**——IINACT 重新加载会中断当前这一轮。

1. 退出游戏，或者至少在一轮练级结束后、插件全部空闲时。
2. 备份原文件：

   ```
   cp ~/.xlcore_cn/installedPlugins/IINACT/2.10.4.3/IINACT.dll ~/.xlcore_cn/installedPlugins/IINACT/2.10.4.3/IINACT.dll.bak
   ```

3. 拷入新文件：

   ```
   cp ~/ff14-dev/IINACT-patched/IINACT.dll ~/.xlcore_cn/installedPlugins/IINACT/2.10.4.3/IINACT.dll
   ```

4. 在 Dalamud 插件列表里重新加载 IINACT（或下次启动游戏自动生效）。

回滚就是把 `.bak` 拷回去。

## 注意

- 这是从 `https://github.com/MeowZWR/IINACT`（国服分支，版本 2.10.4.3）打的补丁，
  只替换 `IINACT.dll` 一个文件，同目录其他 dll 保持原样。
- **插件仓库一更新就会覆盖这个文件**，补丁会丢。更新后需要重新打（见下）。
- 反编译确认过：装机版本的 `MobDataRefresh` 与 `marzent/IINACT` 上游逐字节一致，
  所以这个补丁对上游同样适用。
- 不用 IINACT 的时候，关掉它同样能彻底消除这类卡死——AutoCollect 等插件都不依赖它。

## 怎么重新编译

```bash
git clone https://github.com/MeowZWR/IINACT.git
cd IINACT
git submodule update --init --recursive
git apply ~/ff14-dev/IINACT-patched/MobDataRefresh.patch
# EdgeTTS 是独立的 submodule，需要手动在 EdgeTTS/EdgeTTS.csproj 的
# <TargetFramework> 下面加一行 <EnableWindowsTargeting>true</EnableWindowsTargeting>，
# 否则 macOS 上会报 NETSDK1073。
~/.dotnet/dotnet build IINACT/IINACT.csproj -c Release \
  -p:DalamudLibPath="$HOME/.xlcore_cn/dalamud-local/15.0.4.0-character-entry/" --nologo
```

产物在 `IINACT/bin/Release/win-x64/IINACT.dll`。

## 下载（含 dll 与对应源码）

**https://github.com/Twiliminal/ff14-dalamud/releases/tag/iinact-v2.10.4.3-mobdatafix**

附件含：

| 文件 | 说明 |
|---|---|
| `IINACT.dll` | 修复后的插件本体（2.10.4.3，装机实测过的构建） |
| `iinact-2.10.4.3+mobdatafix-source.tar.gz` | 对应源码：上游 `v2.10.4.3` + 本目录补丁，含子模块 |
| `MobDataRefresh.patch` | 补丁本身 |
| `install/restore.{sh,ps1}` | 安装与回滚 |
| `SHA256SUMS` | 校验值 |

为什么二进制不放仓库树里：IINACT 上游是 **GPL-3.0**，发布修改后的 dll 必须同时提供对应源码。
放在同一个 Release 下，dll 与源码永远成对，也避免仓库里存二进制。需要自己编译时用上面的源码包，注意 EdgeTTS 子模块要加 `<EnableWindowsTargeting>true</EnableWindowsTargeting>`。
