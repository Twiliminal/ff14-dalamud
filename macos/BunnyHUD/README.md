# BunnyHUD Mac 1.1.1

基于 [Bunny HUD 2.0.2](https://github.com/marzent/Bunny-HUD/tree/9bbb71a6ad5e3e86d86625ab8200ebfcc505f934)。在 macOS 上用 Wine 运行 FF14 时，cactbot 机制提示默认放在游戏中上方，Skyline 伤害统计放在右上角。每个页面只开一份，切屏时不重新连接 ACT。

## 使用

- Skyline 自动布局宽度为 1060 点。按 Skyline 缩放 90% 计算，八名队员和极限技可以同排显示。原先自动保存的 800 点宽度也会应用新布局。手动指定的尺寸保持原样，可通过「ACT 悬浮窗归位」恢复默认布局。
- 窄屏下，点击穿透的统计窗口会收成顶部横条，给机制提示留出空间。屏幕可用宽度不足 1060 点时，自动缩小统计页面，切回大屏后恢复。
- 切换显示器、切换桌面或唤醒后自动调整。只移动游戏窗口时，约每 1.5 秒检查一次。跨屏时选择游戏可见面积最大的屏幕。
- 保留手动隐藏、全屏覆盖、点击穿透、缩放和网址设置。可在原有设置中调整位置或尺寸，也可在允许拖动时手动摆放。小屏临时缩小窗口，大屏恢复首选尺寸。
- 在 Bunny HUD 的「Window / 窗口」菜单选择「ACT 悬浮窗归位」，重置这两个窗口的位置、尺寸，并在已加载的 cactbot 页面预览三秒中文文字。预览不发送战斗事件，不播语音。有实际机制提示时跳过文字预览。
- 只处理路径包含 `/raidboss/raidboss.html` 的 cactbot 窗口和 `skyline.dsrkafuu.net` 的统计窗口。窗口位置使用系统逻辑坐标，不读取游戏画面。找不到可见的游戏窗口时保留原位。

## 中文机制播报

- 「窗口 → ACT 本地语音（婷婷）」默认勾选，可以用「试听本地语音」检查声音。取消勾选后立即恢复原 ACT 语音，选择会保存。
- 使用 macOS 已安装的普通话音色，优先选择婷婷。cactbot 加载脚本后自动静音预热，语音通过 Mac 默认音频输出播放。只有语音合成在本机完成，加载在线悬浮窗仍需网络。
- 同一句话在 0.3 秒内只读一次。连续到达的提示合并朗读，最多保留三条待播内容。新提示等到 0.75 秒时可打断上一句。原有文字、触发条件和时间轴不变。
- 只接管 `overlayplugin.github.io/cactbot/ui/raidboss/raidboss.html` 连接本机 OverlayPlugin 时的机制语音。未安装脚本、缺少可用音色、关闭开关或本地语音接口不可用时沿用原 ACT 通道，原通道可能使用在线合成。不会修改其他 ACT 插件的语音配置。

## 构建和回退

在装有 Xcode 的 Mac 上，从仓库根目录运行以下命令。脚本只生成本机架构的本地签名应用，不会退出游戏或替换现有程序。

```sh
bash macos/BunnyHUD/build.sh "$HOME/Downloads/BunnyHUD.app"
```

先退出 Bunny HUD，备份原版应用和 `~/Library/Application Support/Bunny HUD/Overlays.plist`，将新应用放到原路径后打开。保留上游的标识和配置，版本显示为 2.0.2，构建号为 503。上游许可证随应用保留。要回退，退出 Bunny HUD 后换回原版应用。如需恢复原坐标，可同时还原配置备份。

如需启用本地播报，将下列独立文件放到 IINACT 的 cactbot 用户目录，保留已有的 `raidboss.js` 和副本脚本。以下命令适用于国服默认路径。

```sh
dest="$HOME/.xlcore_cn/pluginConfigs/IINACT/cactbot_user/raidboss"
mkdir -p "$dest"
cp -n macos/BunnyHUD/bunnyhud-voice.js "$dest/"
```

重新打开 Bunny HUD 或从「窗口」菜单刷新悬浮窗。菜单从「等待 cactbot」切换为音色名称后即可使用。若要彻底移除本地播报，把 `bunnyhud-voice.js` 移出用户目录后重载悬浮窗即可。无需退出游戏。

构建会运行窗口和语音来源检查。安装了 Node.js 时，可另执行 `node macos/BunnyHUD/VoiceTests.cjs` 测试语音切换、旧版兼容和失败回退。
