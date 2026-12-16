# Sonar 配置补丁

对 `~/.xlcore_cn/pluginConfigs/SonarPlugin.json` 做批量改写的脚本：

- `apply.py`：第一版。
- `apply_v2.py`：当前版。大型 FATE（世界 BOSS 标记的 FATE，游戏 Fate 表 `Unknown8=True`，含版本更新新增）设为**全大区 + 全服播报并带声音**；狩猎全部静音。

**只能在 Sonar 关闭时运行**，脚本会先备份原文件（`.bak-时间戳`）。大 FATE 的 id 列表在脚本顶部 `BIG` 里，游戏版本更新后需要核对。
