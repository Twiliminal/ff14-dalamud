# Mac 国服 FF14

[登录器](launcher/) · [卫月](dalamud/) · [版本检查](check_versions.py)

在仓库根目录执行 `python3 macos/check_versions.py`，可查看本机客户端、登录器、登录器准备的卫月和最近一次启动实际加载的卫月版本。只读本地配置和日志。

| 组件 | 版本 | 功能 |
|---|---|---|
| [BunnyHUD](BunnyHUD/) | 1.1.1 | 机制语音在 Mac 本地合成，机制提示和伤害统计随游戏窗口切屏 |
| [XIVLauncherCN](launcher/Bridge/) | 1.1.2.6 | 连接国服 V3 差分更新，更新后重新检查客户端版本 |
| [Mac V3 更新器](launcher/V3/) | 单跳差分 | APFS 暂存、校验和失败回滚 |
| [登录器后台渲染](launcher/HiddenRenderGuard/) | 1.1.2.6 | 窗口隐藏后暂停绘制 |
| [登录器日志隔离](launcher/OutputGuard/) | 1.0.0 | 避免日志窗口积压输出，阻塞 Wine 和游戏 |
| [登录器扫码节能](launcher/QrIdle/) | 1.0.0 | 去掉扫码成功后仍在运行的取消检测循环 |
| [Mac Wine](wine/FlushBarrier/) | 1.0.0 | 避免进程同步时卡在读取线程寄存器的调用中。编译终端可用[独立环境启动登录器](launcher/open-clean.sh) |
| [卫月更新通道](dalamud/UpdateTrack/) | XIVLauncherCN 1.1.2.6 | 修正公开 Canary 通道的版本选择 |
| [卫月登录黑屏修复](dalamud/CharacterEntry/) | 15.0.4.0 | 进入角色后再加载已启用的插件 |
| [卫月启动防卡](dalamud/HookLog/) | 1.0.0 | 仅接续 15.0.4.0 CharacterEntry，移除两处调试日志中的模块扫描 |

**版本限制**　黑屏补丁只接受原始 15.0.4.0。登录器已准备更新的卫月时，如果游戏仍显示旧版，请先检查是否指定了手动加载路径。不要将旧版 DLL 覆盖到新版目录。

本目录提供补丁源码和测试，不含游戏文件、登录器应用或卫月二进制。仓库中的 [IINACT 安装包](https://github.com/Twiliminal/ff14-dalamud/releases/tag/iinact-v2.10.4.3-overlayfix1) 独立发布。

## 构建

- 登录器与卫月工具使用 .NET 10。Bridge 通过 `-p:LauncherCommon=绝对路径` 引用 `XIVLauncher.Common.dll`，CharacterEntry/Helper 通过 `-p:DalamudBaseline=绝对路径` 引用相应的 `Dalamud.dll`。补丁工具使用 Mono.Cecil，可通过 `-p:CecilPath=绝对路径` 指定本地 DLL。
- V3 更新器源自 [FFXIVQuickLauncher4MacOS](https://github.com/myweihp/FFXIVQuickLauncher4MacOS/tree/7cc06565d3bdc7f693b82223ccef7e9d0976626b)。构建解码器时，令 `XDELTA3_DIR` 指向该版本的 `src/XIVLauncher.XdeltaShim/vendor/xdelta3`。联网签名下载需自行配置 `FF14_V3_CDN_KEY`，仓库不包含密钥。
- 在 `macos/launcher/V3` 下运行 `sh build-native.sh`，再运行 `python3 test_native.py ./mac-vcdiff-cow`。运行 `python3 test_updater.py` 需要本机安装 xdelta3，或通过 `XDELTA3_CLI` 指定其路径。测试只写入临时目录。
