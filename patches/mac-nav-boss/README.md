# MappingTheRealm 2.0.0.5 · BossMod 国服 7.5.8.7

适用于 Mac 国服卫月 API 15，以及已安装国服 BossMod 7.5.8.5 的环境。补丁版本为 1.0.0。

- [MappingTheRealm 2.0.0.5](https://github.com/PunishXIV/MappingTheRealm/releases/tag/2.0.0.5) 使用原版。检查卫月依赖和 BOCCHI 使用的九个导航接口，保留原配置、网格缓存和移动偏好。
- [BossMod 国服 7.5.8.7](https://github.com/44451516/ffxiv_bossmod/releases/tag/v7.5.8.7) 保留首领主窗口出现时展开、没有图形时跳过绘制、Mac 描边预编译。镜头矩阵和视口仍逐帧更新。沿用国服版的移动边界检查、技能循环及机制模块。

## 构建

需 .NET 10 SDK 和 x64 .NET 10 运行时。将 `DALAMUD_HOME` 指向国服卫月库目录，`DOTNET_X64` 指向 x64 版 `dotnet`，`SQPACK` 指向国服客户端的 `game/sqpack`。描边使用[原有构建工具](../mac-compat/)，已有匹配的着色器时可设置 `STROKE_DIR` 直接复用。否则会在独立 Wine 环境编译。

```bash
export DALAMUD_HOME DOTNET_X64 SQPACK
stage=$(mktemp -d)
curl -fL https://github.com/44451516/ffxiv_bossmod/releases/download/v7.5.8.7/latest.zip -o "$stage/boss.zip"
curl -fL https://github.com/PunishXIV/MappingTheRealm/releases/download/2.0.0.5/latest.zip -o "$stage/mtr.zip"
./build.sh "$stage/update" "$stage/boss.zip" "$stage/mtr.zip"
```

构建脚本校验两个原始压缩包的 SHA-256。BossMod 主程序只改动两个方法并增加一个绘制判断。工具会复核原始指令、资源和符号，运行窗口、绘制队列、泽莲尼娅和永远之暗的离线测试。全部通过才会在 `update/ready/BossMod/` 生成八个增量文件。构建过程不会写入游戏或已安装插件。

## 安装与回退

1. 备份两个插件、配置和自定义预设。等脱战、停止移动后暂停正在使用导航的功能，记录原模式。
2. 停用 BossMod，把 `ready/BossMod/` 下的八个文件覆盖到原先登记的国服 7.5.8.5 目录，再启用。保留原目录和用户配置。卫月中确认实际版本为 7.5.8.7。
3. 在卫月通过 [Puni.sh 主源](https://love.puni.sh/ment.json) 更新 MappingTheRealm。核对目标版本 2.0.0.5，保留原安装登记。等当前地图网格可用后，恢复之前的活动模式。
4. 如需回退，暂停相关功能，停用对应插件并恢复备份版本。用户自定义预设位于 `pluginConfigs/BossMod/autorot/`。插件目录下的 `DefaultRotationPresets.json` 属于内置预设，首次加载会升级格式。

## 已知限制

- 在国服卫月 15.0.4.0 下，MappingTheRealm 2.0.0.2 和 2.0.0.5 的跨服选择窗口都有四个 `AddonWorldTravelSelect` 成员无法解析。工具逐项报告这四个成员，遇到其他受检接口缺失则停止。未实测跨服切换。
- 未加载 vnavmesh 时，BossMod 的自动生成地图功能会提示缺少 `vnavmesh.Query.Mesh.IsPointOnMesh`。本次沿用原导航插件启用状态。在新月岛北部已验证 MappingTheRealm 导航。
