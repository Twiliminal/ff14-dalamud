# BunnyHUD Mac 1.0.0

基于 [Bunny HUD 2.0.2](https://github.com/marzent/Bunny-HUD/tree/9bbb71a6ad5e3e86d86625ab8200ebfcc505f934)。在 macOS 上用 Wine 运行 FF14 时，cactbot 机制提示默认放在游戏中上方，Skyline 伤害统计放在右上角。每个页面只开一份，切屏时不重新连接 ACT。

## 使用

- 切换显示器、切换桌面或唤醒后自动调整。只移动游戏窗口时，约每 1.5 秒检查一次。跨屏时选择游戏可见面积最大的屏幕。
- 保留手动隐藏、全屏覆盖、点击穿透、缩放和网址设置。可在原有设置中调整位置或尺寸，也可在允许拖动时手动摆放。小屏临时缩小窗口，大屏恢复首选尺寸。
- 在 Bunny HUD 的「Window / 窗口」菜单选择「ACT 悬浮窗归位」，重置这两个窗口的位置、尺寸，并在已加载的 cactbot 页面预览三秒中文文字。预览不发送战斗事件，不播语音。有实际机制提示时跳过文字预览。
- 只处理路径包含 `/raidboss/raidboss.html` 的 cactbot 窗口和 `skyline.dsrkafuu.net` 的统计窗口。窗口位置使用系统逻辑坐标，不读取游戏画面。找不到可见的游戏窗口时保留原位。

## 构建和回退

在装有 Xcode 的 Mac 上，从仓库根目录运行以下命令。脚本只生成本机架构的本地签名应用，不会退出游戏或替换现有程序。

```sh
bash macos/BunnyHUD/build.sh "$HOME/Downloads/BunnyHUD.app"
```

先退出 Bunny HUD，备份原版应用和 `~/Library/Application Support/Bunny HUD/Overlays.plist`，将新应用放到原路径后打开。保留上游的标识和配置，版本显示为 2.0.2，构建号为 501。上游许可证随应用保留。要回退，退出 Bunny HUD 后换回原版应用。如需恢复原坐标，可同时还原配置备份。
