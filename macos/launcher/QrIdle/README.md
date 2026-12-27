# XIVLauncherCN 扫码节能 1.0.0

旧版扫码成功后仍在循环检查取消按钮，可能长期占用一个 CPU 核心。此补丁让取消按钮直接调用现有的取消操作。离开扫码页后清除回调，再次扫码时重新绑定。

适用于本仓库已修复隐藏窗口渲染的 Mac 国服 1.1.2.6 本地签名版。安装工具按文件指纹匹配，复用相邻的 [日志隔离工具](../OutputGuard/)。需要 Python 3.8 或更新版本，安装时还需要 .NET 10 SDK 和 Rosetta。

在仓库根目录运行以下命令。默认目标为 `/Applications/XIVLauncherCN.Core.app`。

```sh
python3 macos/launcher/QrIdle/install.py check
python3 macos/launcher/QrIdle/install.py install
```

工具在临时目录里测试原版和新版，模拟扫码成功、取消、连续点击、关闭和重试。测试在登录器主程序运行前退出，不读取账号或发起登录。通过后更换核心和签名文件，保留已有启动脚本。下次正常打开登录器时生效。

备份位于 `~/.xlcore_cn/backups/launcher-qr-idle/1.0.0`。还原时请按安装的相反顺序操作。如已先装日志隔离，再装扫码节能，先执行下面的命令还原扫码节能。

```sh
python3 macos/launcher/QrIdle/install.py restore
```
