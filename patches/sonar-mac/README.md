# Sonar Mac 1.0.0

适配 Mac 国服 SonarPlugin 15.758.0.0。仅生成 `SonarUtils.dll`，保留插件版本和播报配置。

## 修复范围

Sonar 启动时同时建立地图、狩猎和危命索引。首次向空缓存写入第 7 条记录时，扩容会触发依赖库的一次性能测试。窗口初始化要等地图索引完成。Wine 下可以脱离游戏复现这段长等待。

补丁为字典和集合提供原版的 15 档分片数量，未列出的输入仍调用原方法。保留原版并发控制、关键词、排序、通知和网络逻辑，不更改 MTR 启动选项。上游更新可能覆盖补丁。

## 离线构建

需要 .NET 10 SDK、x64 版 .NET 10 运行时、卫月库和原版插件完整目录。在本目录运行以下命令。

```bash
export DALAMUD_HOME="$HOME/.xlcore_cn/dalamud-local/15.0.4.0-character-entry"
export DOTNET_X64="/path/to/x64/dotnet"
bash build.sh "/path/to/original/15.758.0.0" "$HOME/Desktop/sonar-mac-1.0.0"
```

构建器核对版本和四个原版文件的 SHA-256，拒绝重复应用及覆盖已有输出。两个独立进程对照中文索引、样例查询、空搜索列表和并发读写，另一个进程核对扩容表及回退。输出只包含通过检查的文件。

## 安装与回退

1. 在卫月停用 Sonar，将原版目录备份到 `installedPlugins` 外。用生成的文件替换 `installedPlugins/SonarPlugin/15.758.0.0/SonarUtils.dll`，再启用 Sonar。
2. 如果保留当前游戏会话，可在下次正常启动时加载。查看 `dalamud.log`，核对 `Sonar Main Overlay Initialized` 到 `Sonar Commands Initialized` 的耗时，以及 `Finished loading SonarPlugin`。
3. 回退时停用 Sonar，还原同版备份中的 `SonarUtils.dll` 后重新启用。离线索引测试不覆盖在线播报和实际进岛。
