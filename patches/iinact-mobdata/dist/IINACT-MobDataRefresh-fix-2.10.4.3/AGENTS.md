# AGENTS.md

> 给 AI 的话：这个目录是一个已经修好的 IINACT 插件修复包。
> 如果你是来帮用户装它，走 README.md 的「装法」。
> 如果你是来**复核或复现**这个修复，按下面的流程做，每一步都要给出证据（日志原文、反编译片段、
> 编译输出），不要只给结论。

---

## 背景

FF14 跑在 Mac 上（XIVLauncher-CN，Wine + DXMT，Apple Silicon 经 Rosetta 转译 x86-64），
游戏会整段卡死 6~20 秒再恢复，重开游戏后归零，进副本更容易出现。

## 复现与复核步骤

### 1. 先从日志确认，不要先怀疑用户自己的插件

读 `~/.xlcore_cn/logs/dalamud.log`（连带滚动出来的旧日志文件），把所有

```
[HITCH] Long <类型>::<方法> detected, <N>ms > <阈值>ms
```

按耗时排序列出来。数量级上的异常只有一个：`IINACT.FfxivActPluginWrapper::MobDataRefresh`，
5.9 / 8.8 / 17.8 / 17.9 / 18.4 秒，同一场会话内递增。其他插件（GatherBuddyReborn、Questionable、
AutoHook、Lifestream、AutoCollect）最大也就一百到几百毫秒，不是一个量级。

再找「两条日志间隔 > 10 秒、且被一条 HITCH 收尾」的窗口——那是卡死的现场。

注意：画面停住但插件日志还在动的那一类，不在 Dalamud 日志里，那是 DXMT（D3D→Metal）渲染侧，
不要混进这个结论。

### 2. 反编译确认，顺便确认装机版是不是原版

反编译 `~/.xlcore_cn/installedPlugins/IINACT/<版本>/IINACT.dll`，读
`IINACT/FfxivActPluginWrapper.cs` 里的 `MobDataRefresh`。

**装机版可能不是 marzent/IINACT 上游**。看 dll 里的 `RepositoryUrl` 字符串，国服常见的是
`https://github.com/MeowZWR/IINACT`（多一个 EdgeTTS / TTS 子模块）。不过 `MobDataRefresh`
两边逐字节一致，所以补丁通用；重建时必须用装机版对应的那个分支，否则替换后缺类型。

### 3. 机制

`MobDataRefresh` 订阅在 `IFramework.Update` 上——**游戏主线程**。每次刷新对 mob 数组最多
200 个 actor 各调一次 `SafeMemoryReader.dll` 的 `ReadMemory`，每个约 10,192 字节：

```csharp
for (var i = 1; i < mobArraySize; i++)                                   // 200 槽
    ReadMemory(mobDataOffsets[i], (nint)*(mobArrayAddress + i), combatantSize);
```

`SafeMemoryReader` 是 SEH 保护的进程内 `memcpy`（导入表里没有 `ReadProcessMemory`），
读失败返回 -1。Wine + Rosetta 下这条路径要穿两层翻译，单次成本远高于原生 Windows；
actor 释放后指针变野，失败逐个累积，主线程就被摁住了。原版还**忽略返回值**：读失败时会把
上一轮遗留的缓冲当成新数据交给 CombatantManager。

### 4. 改法（完整 diff 见 MobDataRefresh.patch）

- 主线程只做一件极便宜的事：把已经拷到本地的 1600 字节指针表再快照一份。
- 200 次实际读取全部挪到本来就存在的扫描线程 `ScanMemory`（新增 `ScanMobArray()`）。
- 读取**检查返回值**，失败就把该槽位置零（当作 actor 不存在），不再拿旧缓冲冒充新数据。
- `refreshPending` 让「一次扫描」互斥：没跑完时主线程不发布新快照，既不会被覆盖，也不会
  让信号量堆积。
- `mobSnapshotDirty` 保证每帧的快速路径只是让 CombatantManager 拿旧指针重算，不重复读内存
  ——否则后台读取量会比原来多一个数量级。
- 补了 `Read64()` 返回 0 时的空指针解引用防护（原版会直接 `*null`）。

### 5. 重新编译

```bash
git clone https://github.com/MeowZWR/IINACT.git
cd IINACT
git submodule update --init --recursive
git apply MobDataRefresh.patch
```

`EdgeTTS` 是独立 submodule，macOS 上要在 `EdgeTTS/EdgeTTS.csproj` 的 `<TargetFramework>`
下面加一行 `<EnableWindowsTargeting>true</EnableWindowsTargeting>`，否则报 `NETSDK1073`。

```bash
~/.dotnet/dotnet build IINACT/IINACT.csproj -c Release \
  -p:DalamudLibPath="$HOME/.xlcore_cn/dalamud-local/<你的 Dalamud 版本>/" --nologo
```

产物在 `IINACT/bin/Release/win-x64/IINACT.dll`。

### 6. 验证

反编译产物，确认 `MobDataRefresh` 里已经没有 `ReadMemory` 调用，只剩指针表拷贝；
`ReadMemory` 只出现在 `ScanMobArray`（扫描线程）。必要时比对 `SHA256SUMS`。

### 7. 安装

先备份原 dll。游戏开着也能装——用 `mv` 改名替换，直接覆盖会被文件占用挡住。
**只替换 `IINACT.dll` 一个文件**，同目录其他 dll 保持原样（替换前核对尺寸确认依赖没变）。
装完让用户回 Dalamud 插件列表重新加载 IINACT，不要让它热更正在跑的任务。

## 边界

- 本补丁只对应 **IINACT 2.10.4.3**（国服分支 `MeowZWR/IINACT`）。版本不符不要硬装。
- 插件仓库一更新就会覆盖这个文件，补丁会丢，需要重打。
- 不打补丁也行：练级期间直接在插件列表里禁用 IINACT，效果一样——自动练级那套插件都不依赖它。
- 这些改动只影响 ACT 解析数据的刷新路径，不碰游戏内存布局，不碰任何系统设置。
