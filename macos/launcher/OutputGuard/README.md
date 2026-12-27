# XIVLauncherCN 日志隔离 1.0.0

适用于 Mac 国服登录器的 Platypus 文本窗口版。运行时间较长时，窗口可能来不及排版，写满共享管道，导致 Wine 和游戏一起停顿。

补丁让登录器及其子进程的标准输出和错误输出写入 `/dev/null`。窗口只在登录器异常退出时显示退出码和日志位置。控制台专有的输出不再保留，登录器、卫月和 IINACT 各自写入的文件日志仍可使用。

## 安装

在仓库根目录用 Python 3.8 或更高版本执行以下命令。默认目标为 `/Applications/XIVLauncherCN.Core.app`，下次启动生效。

```sh
python3 macos/launcher/OutputGuard/install.py check
python3 macos/launcher/OutputGuard/install.py install
```

工具只处理已匹配的原始启动脚本和本地临时签名外壳。它在副本上更新脚本并重新签名，验证后替换脚本及外壳签名相关文件。登录器核心、游戏和卫月配置保持原样。可用 `--app` 指定其他位置。

## 还原

原件按核心文件的 SHA-256 保存到 `~/.xlcore_cn/backups/launcher-output-guard/`。还原时使用同一应用路径及其配套备份。

```sh
python3 macos/launcher/OutputGuard/install.py restore
```

运行 `python3 macos/launcher/OutputGuard/test_output_guard.py` 可离线测试窗口停止读取时的输出、文件日志和退出码。测试使用模拟程序，不启动游戏。
