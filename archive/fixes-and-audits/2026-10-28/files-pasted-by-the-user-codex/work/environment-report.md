# KeyboundAuto 本机只读环境调查

调查日期：2026-10-28（Asia/Shanghai）。仅检查文件、版本、进程和已有日志，未修改启动器、游戏、Dalamud、Wine、插件配置或网络。

## 已确认事实

| 项目 | 实测结果 | 证据 |
|---|---|---|
| macOS | 26.5.2，build 25F84 | `sw_vers` |
| 当前机器架构 | arm64（Apple Silicon） | `uname -m` |
| 国服启动器 | `/Applications/XIVLauncherCN.Core.app`，1.63 | Info.plist `CFBundleShortVersionString`；进程在运行 |
| 游戏 | `/Users/twiliminal/ff14/game/ffxiv_dx11.exe` | 进程显示 `Z:\Users\twiliminal\ff14\game\ffxiv_dx11.exe` |
| 国服客户端版本 | `2026.10.06.0000.0000` | `ffxivgame.ver` |
| 当前 Dalamud | 15.0.3.8；FFXIVClientStructs commit cff64c4ae [9472] | `logs/dalamud.log` 2026-10-28 20:15:24 “This is Dalamud - Core: 15.0.3.8, CS: cff64c4ae [9472]” |
| Dalamud 已加载 | 已有会话完成 ImGui 初始化和插件启动加载 | 同一日志 20:15:31 “Scene & ImGui setup OK!”；20:15:38 “Loaded plugins on boot” |
| 插件 API | 本机已安装插件清单标为 API 15；最终应以目标 SDK 和程序集检查为准 | 本机已有插件清单与 Dalamud troubleshooting 摘要 |
| Wine | wine-10.0；本机 wine64 可执行文件为 Mach-O x86_64 | `wine64 --version`、`file` |
| 游戏中 .NET 宿主 | Windows x64 .NET 10.0.1 | `.xlcore_cn/runtime/dotnet.exe` 是 PE32+ x86-64；shared runtime 目录 10.0.1 |
| Dalamud 目标框架 | net10.0，要求 Microsoft.NETCore.App 和 Microsoft.WindowsDesktop.App 10.0.0，rollForward LatestMinor | `Dalamud.runtimeconfig.json` |
| 本机可用开发 SDK | .NET SDK 10.0.401，MSBuild 18.9.11，宿主 10.0.12 arm64 | 下述绝对路径运行 `dotnet --info` 成功 |
| PATH 的 dotnet | 未找到 | `command -v dotnet` 无输出 |

开发 SDK 实际路径：

```text
/Users/twiliminal/Documents/Codex/2026-10-01/referenced-chatgpt-conversation-this-is-an-2/work/dotnet-sdk/dotnet
```

此 SDK 含 Microsoft.NETCore.App.Ref 10.0.12、Microsoft.AspNetCore.App.Ref 10.0.12、Microsoft.NETCore.App.Host.osx-arm64 10.0.12；当前检查未发现 WindowsDesktop 引用包。若项目使用 `net10.0-windows`，须检查 Dalamud SDK 是否引入桌面引用，并按实际 restore/build 结果记录；不能仅凭存在 SDK 宣称可编译。

## 本机 Dalamud 程序集

当前游戏使用的版本目录：

```text
/Users/twiliminal/.xlcore_cn/dalamud/Hooks/15.0.3.8/
```

关键文件已存在：

- `Dalamud.dll`
- `FFXIVClientStructs.dll`
- `Dalamud.Bindings.ImGui.dll`
- `Dalamud.Common.dll`
- `InteropGenerator.Runtime.dll`
- `ImGuiScene.dll`
- `Lumina.dll`
- `Lumina.Excel.dll`
- `Newtonsoft.Json.dll`
- `TerraFX.Interop.Windows.dll`

另有 `/Users/twiliminal/.xlcore_cn/dalamud/Hooks/dev/`，但当前进程和日志指向 15.0.3.8；不能仅因为 dev 存在就将它当作当前运行版本。

`Dalamud.dll` 是 x86-64 托管 PE DLL。开发 SDK 的原生平台是 macOS arm64，游戏宿主平台是 Wine 中的 Windows x64；插件应编译为与宿主兼容的托管类库，不应按 `osx-arm64` 生成原生应用。

## 路径映射与已有开发插件机制

Wine prefix：

```text
/Users/twiliminal/.xlcore_cn/wineprefix
```

实际软链接：

```text
dosdevices/z: -> /
dosdevices/c: -> ../drive_c
```

因此：

| macOS 路径 | 游戏/Wine 中路径 |
|---|---|
| `/Users/twiliminal/.xlcore_cn/devPlugins/KeyboundAuto/KeyboundAuto.dll` | `Z:\Users\twiliminal\.xlcore_cn\devPlugins\KeyboundAuto\KeyboundAuto.dll` |
| `/Users/twiliminal/Documents/Codex/.../KeyboundAuto.dll` | `Z:\Users\twiliminal\Documents\Codex\...\KeyboundAuto.dll` |
| `<prefix>/drive_c/foo` | `C:\foo` |

本机 `dalamudConfig.json` 已启用 DevMode，DevPluginLoadLocations 中已有另一开发插件的 DLL 路径，证明当前配置使用 Wine 格式绝对 DLL 路径。该开发插件不是本次任务交付，不应更改它。未为 KeyboundAuto 新增配置，未尝试热加载。

## 国际服与其他安装检查

`/Applications` 发现 XIVLauncherCN.Core 与 CrossOver；未在 `/Applications/XIV on Mac.app`、`~/Applications/XIV on Mac.app`、`~/Library/Application Support/XIV on Mac`、`~/.xlcore` 或 `~/.xivonmac` 常见路径发现国际服 XIV on Mac。本结论限于以上检查范围，不能证明其他卷或非标准路径完全不存在。当前实测宿主为国服兼容启动器，国际服需独立验证 API、clientstructs 和小游戏 UI。

## 日志位置与实测边界

已有完整宿主日志仍保留在原路径：

```text
/Users/twiliminal/.xlcore_cn/logs/dalamud.log
/Users/twiliminal/.xlcore_cn/logs/dalamud.boot.log
/Users/twiliminal/.xlcore_cn/logs/dalamud.injector.log
/Users/twiliminal/.xlcore_cn/logs/dalamud.crashhandler.log
/Users/twiliminal/.xlcore_cn/logs/launcher.log
```

日志含玩家、第三方仓库与异常诊断等信息，交付报告仅摘录必要版本和初始化状态，不复制整份个人日志。

本调查没有进入魔光键影，没有读取目标 Addon，没有发送字符；已确认宿主现有插件加载，不代表 KeyboundAuto 已加载或能自动打字。当前进程是否位于小游戏、实际节点/AtkValue 语义、重复目标编号、确认字符数来源及 Windows/Wine 字符输入机制均待插件实机探测。
