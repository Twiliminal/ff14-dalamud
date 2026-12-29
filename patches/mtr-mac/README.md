# MTR Mac 导航 1.0.0

适用于国服卫月 15.0.4.0 CharacterEntry、MappingTheRealm 2.0.0.6 和 BOCCHI 5.1.0.2。只生成 MTR 的主库和 Core 库，保留上游版本号。构建器会核对两个原版文件的 SHA-256，其他版本或已经修改过的文件会被拒绝。

## 改动范围

- 新月岛北征之章（1346）保留步行、普通跳跃与 24 米内的局部落差搜索。局部搜索没找到路时，略过逐边扫描全岛落点的分支，继续原有的跳点搜索。少数依赖远处跳崖的路线可能会绕路或找不到捷径。
- 副本 1345 保留碰撞检测、采样点和连通性计算，跳过发生异常的边缘补点。窄边可走范围可能变小。初建与动态更新共用地图编号。该图的地面和跳跃缓存采用不同的构建标识，切换或回退时需要重新建图。
- 其他地图沿用原逻辑。补丁根据两次访问异常的调用栈避开相关路径，无法据此确定底层内存异常的成因。没有关闭 Sonar 或全局导航。

## 构建与使用

从未修改的完整插件备份构建。需要 .NET 10 SDK、x64 版 dotnet 和本机卫月库。进入本目录后运行以下命令。

```bash
export DALAMUD_HOME="$HOME/.xlcore_cn/dalamud-local/15.0.4.0-character-entry"
export DOTNET_X64="/path/to/x64/dotnet"
bash build.sh "/path/to/original/2.0.0.6" "$HOME/Desktop/mtr-mac-1.0.0"
```

输出目录必须是新目录。构建脚本检查 19 个导航接口，并执行建图、落差和地图切换测试。国服已有的 4 个跨服窗口接口缺失会单独列出，补丁不涉及跨服。

1. 在卫月停用 MTR，等卸载完成。将整个原版目录备份到 `installedPlugins` 外。将生成的 `MappingTheRealm.dll` 和 `MappingTheRealm.Core.dll` 一起替换到 `installedPlugins/MappingTheRealm/2.0.0.6/`。
2. 使用 [导航启动顺序工具](../mac-nav-boss/#进岛卡在更新导航网格) 可恢复 Sonar、MTR、BOCCHI 的串行顺序。只临时使用时，在游戏里输入 `/xlenableplugintemp MappingTheRealm`。临时启用不会更改下次登录的开关。
3. BOCCHI 日志出现 `Dynamic pathfinding service has been updated to MappingTheRealm` 表示已识别导航。地图建好后还会出现 `Mesh for territory`。需要回退时停用 MTR，成对还原两个原版文件和备份的插件清单。无需清空整个网格目录。

离线路线检查见[导航检查](../mac-nav-boss/#离线检查)。在有跳跃数据的北岛、南岛和幻境村缓存上验证，不能替代实机进岛或副本测试。
