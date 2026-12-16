# 本地同步

把仓库源码版本与 `~/.xlcore_cn/devPlugins` 里已装版本对齐，让任何 agent / 人一条命令就能同步。

```bash
python3 tools/sync/sync_local.py            # 只检查：打印 仓库版本 vs 本地已装版本
python3 tools/sync/sync_local.py --pull     # 先 git pull 再检查
python3 tools/sync/sync_local.py --apply    # 过期就编译并部署（卫月自动重载，不用退游戏）
```

- 版本来源：仓库里各 csproj 的 `<Version>`；本地版本读已装插件 json 的 `AssemblyVersion`。
- 部署覆盖到已登记的那个目录（目录名可能是旧版本号，如 `visland/0.0.0.154/`），卫月看的是文件内容。
- 本地比仓库新时不会覆盖，会提示「有人直接改了本地？」——先确认来源。
