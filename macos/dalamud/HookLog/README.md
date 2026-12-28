# 卫月启动防卡 1.0.0

仅适用于 Mac 国服卫月 15.0.4.0 的 [CharacterEntry](../CharacterEntry/) 构建。输入 `Dalamud.dll` 的 SHA-256 必须为 `e6124d76109f3645dcc45537ee6295dd60fd6648602deea37cc70c0c62677d73`。不能对已修复的 DLL 重复应用。

插件注册钩子时，卫月在共享锁内为调试日志查询模块名。即使关闭详细日志，Wine 仍可能卡在枚举进程模块的调用中，使游戏主线程一直等锁。此时屏幕可能停在「正在更新导航网格」。

补丁只改变 `HookManager.RegisterUnhooker` 和 `Unhooker.Unhook` 两处日志的地址表示，保留完整十六进制地址，省去模块名。钩子行为、锁、插件加载顺序和导航设置保持原样。

## 构建与验证

使用 .NET 10 SDK。`DALAMUD_HOME` 指向已应用 CharacterEntry 的完整卫月目录，`DOTNET_X64` 指向 x64 .NET 10 的 `dotnet` 文件。在本目录运行以下命令。

```bash
export DALAMUD_HOME DOTNET_X64
stage=$(mktemp -d)
./build.sh "$stage/output"
```

构建会对比方法、资源和程序集引用，检查 x64 编译、地址精度、并发格式化和 CharacterEntry 回归用例。通过后产物位于 `$stage/output/ready/Dalamud.dll`。离线测试不覆盖真实 Wine 进程的线程调度。

## 安装和回退

1. 用 `python3 macos/check_versions.py` 从仓库根目录核对实际加载路径。保留同目录原 DLL 的独立备份。
2. 游戏关闭后只替换手动指定的 15.0.4.0 CharacterEntry 目录中的 `Dalamud.dll`。保留登录器准备的其他版本。卫月核心需随游戏重新启动。
3. 进入角色后检查插件能否完成加载、地图切换后导航是否就绪、寻路时画面是否持续响应。回退时关闭游戏，恢复同一目录原 DLL。
