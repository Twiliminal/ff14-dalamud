# 上游基线与合并方式

- 上游仓库：https://github.com/awgil/ffxiv_visland
- 本分支基线：`49b1b3e`（2026-11-15，`nullable`）
- 本仓库保留了完整的 `.git`，但作为仓库的一部分入库时上游的历史不再单独存在；需要合并上游时按下面做。

## 方式一：用补丁叠到新上游（推荐）

`patches/visland-templates/visland-changes.patch` 是早期快照，**已过时**，仅作参考。
当前改动请以 `MODIFICATIONS.md` 为准，用 git 自身导出：

```bash
# 在一个干净的上游检出里
git clone https://github.com/awgil/ffxiv_visland /tmp/visland-upstream
cd /tmp/visland-upstream
git checkout <新的上游 commit>
git apply --3way /path/to/our-visland.patch   # 见下
```

生成「我们相对基线」的补丁：

```bash
cd plugins/visland-island
git diff 49b1b3e -- ffxiv_visland > /tmp/our-visland.patch
```

## 方式二：恢复 upstream 远程

```bash
cd plugins/visland-island
git remote add upstream https://github.com/awgil/ffxiv_visland
git fetch upstream
git log --oneline upstream/master -5
git diff 49b1b3e..upstream/master --stat      # 先看上游改了什么
```

然后手工合并。合并时的注意点：

1. **界面汉化最麻烦**：`GatherWindow.cs`、`FarmWindow.cs` 等文件上游几乎每次都有改动。建议先合并逻辑（`git checkout --theirs` 上游版），再用 `tools/routes/apply_zh.py` + `tools/routes/zh.json` 重新套一遍汉化。
2. `GatherRouteDB.cs` 的新配置项要在 `Deserialize` / `Serialize` 里成对保留，否则用户设置会丢。
3. `GatherRouteExec.cs` 里的 `Pathfind` 两处改动很小，合并后确认仍在。
4. 上游若改动了路线数据格式（`Waypoint` 字段），需要重新生成 `Gathering/Data/IslandRoutes.json`，见 `tools/routes/README.md`。

## 版本号

上游版本写在 `<Version>`（csproj），构建时会写进 `visland.json`。本分支从 `0.0.0.154` 起递增最后一段，与上游版本号无对应关系，CHANGELOG 里有完整列表。
