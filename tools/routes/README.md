# 无人岛路线工具

从 Visland 官方 wiki 抓取路线预设，去重、翻译、生成插件内置数据。

| 文件 | 说明 |
|---|---|
| `extract.py` | 解析 wiki 页面里的路线代码（明文 JSON 或 gzip+base64），按坐标去重，输出 `all.json` |
| `zh.json` | 界面英中对照表（约 167 条），供 `apply_zh.py` 使用 |
| `apply_zh.py` | 批量替换插件界面英文为中文。只处理界面绘制行，跳过日志、异常、配置读写 |
| `all.json` | 原始抽取结果（中 + 英，含重复） |
| `IslandRoutes.json` | 去掉重复、分组、英文名翻成中文后的最终路线（60 条），会拷进插件 `Gathering/Data/` |

## 重新生成

```bash
cd tools/routes
# 1. 准备 wiki 副本（refs/awgil_ffxiv_visland.wiki 下）
python3 -I extract.py \
  "../../refs/awgil_ffxiv_visland.wiki/Island‐Sanctuary‐Routes-(Simplified-Chinese)-无人岛采集路线中文版.md" \
  "../../refs/awgil_ffxiv_visland.wiki/Island-Sanctuary-Routes.md" all.json
# 2. 再按 CHANGELOG 里 0.0.0.155 的做法去重 / 翻译 / 分组，生成 IslandRoutes.json
cp IslandRoutes.json ../../plugins/visland-island/ffxiv_visland/Gathering/Data/
```

采集点数据 `IslandNodes.json` 由 `IslandRoutes.json` 里 `InteractWithOID=2012985` 的交互点汇总得到（同时导出游戏内对象名，把英文名映射成中文）。

wiki 页面更新后（新增素材路线）重新跑一遍即可；注意检查路线里的 `ZoneID` 与 `Movement` 字段是否被上游改动。
