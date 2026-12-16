# Apple Silicon Mac：KeyboundAuto 0.2.2

0.2.2直接使用用户已验证的KeyKing玩法代码，安装目录仍为`/Users/twiliminal/.xlcore_cn/devPlugins/KeyboundAuto/`。在`/xlplugins`列表把KeyboundAuto关再开，输入`/keyboundauto`，确认标题0.2.2后勾选“启用打字辅助”。自动排本/防暂离按需单独开启。

DLL路径仍是`Z:\Users\twiliminal\.xlcore_cn\devPlugins\KeyboundAuto\KeyboundAuto.dll`。若路径未登记，先通过`/xlsettings → Experimental → Dev Plugin Locations`添加完整DLL路径、勾选启用并保存。

构建使用Mac原生.NET10 SDK，目标是Wine中的Windows x64 Dalamud API15，不使用osx-arm64 RID，不需要Windows虚拟机。项目根目录：

```bash
keybound_dotnet='/Users/twiliminal/Documents/Codex/2026-10-01/referenced-chatgpt-conversation-this-is-an-2/work/dotnet-sdk/dotnet'
export DALAMUD_HOME='/Users/twiliminal/.xlcore_cn/dalamud/Hooks/15.0.3.8'
KEYBOUND_DOTNET="$keybound_dotnet" bash scripts/build.sh
```

独立宿主检查为`KEYBOUND_RUN_FAKE_TESTS=1 KEYBOUND_DOTNET="$keybound_dotnet" bash scripts/verify-wine-host.sh`。它不实例化插件、不向游戏发送按键；其离线用例主要覆盖保留的开发框架，不能代替原代码移植的实际一局。

安装保留DLL、Core DLL、manifest、deps与`images/icon.png`。图标为256×256 PNG，自定义DalamudPackager.targets确保进入zip；若卫月缓存旧图，用`/xldev → Plugins → Clear cached images/icons`刷新。

每次加载打字默认关闭。旧WordIntervalMs/IntervalFluctuationPercent/AntiAfkIntervalSeconds设置名仍可读入原版Interval/IntervalFluctuation/AntiAfkInterval。`/keyboundauto start`和`stop`可启停打字；防暂离和自动排本使用各自开关。

主日志在`/Users/twiliminal/.xlcore_cn/logs/dalamud.log`。原始日志保留在原处，交付只存必要过滤证据。来源与限制见[README](README.md)及[工作流记录](docs/KEYKING_WORKFLOW.md)。原版防暂离不保证避免任务搜索处罚，这轮没有改防惩罚逻辑。
