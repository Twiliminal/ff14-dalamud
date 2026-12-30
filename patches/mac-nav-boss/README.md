# Mac 导航与 BossMod 1.0.4

导航启动顺序适用于国服卫月 15.0.4.0 CharacterEntry 串行加载版。BossMod 补丁单独适用于国服 7.5.8.7。两项可以分开使用。

- MappingTheRealm 2.0.0.6 请使用 [MTR Mac 导航](../mtr-mac/)。本目录的启动顺序与离线检查兼容该版本。
- 旧版新月岛使用原版 [MappingTheRealm 2.0.0.2](https://github.com/PunishXIV/MappingTheRealm/releases/tag/2.0.0.2) 和同版缓存。构建脚本也接受 2.0.0.5，检查 19 个导航接口，不修改导航 DLL。
- [BossMod 国服 7.5.8.7](https://github.com/44451516/ffxiv_bossmod/releases/tag/v7.5.8.7) 保留首领主窗口出现时展开、没有图形时跳过绘制、Mac 描边预编译。镜头矩阵和视口仍逐帧更新。沿用国服版的移动边界检查、技能循环及机制模块。

## 主雷达圆盘贴顶

圆形场地水平居中，上沿紧贴标题栏下方。底下依次显示个人警告、全局提示、当前和后续机制。提示出现或消失时圆盘位置不变，开启方位名称会给北向字母留出空间。方形场地、回放和独立提示窗沿用原布局。

窗口高度不足时，提示会覆盖圆盘下沿。继续缩小时圆盘底部可能被裁掉，调低「雷达战斗区域缩放比例」即可缩小圆盘。

## 雷达只剩标题栏

当主雷达已展开，宽或高仍小于 96 个界面单位时，恢复到至少 520 × 660，随界面缩放。保留更大的边长和原位置。正常大小的雷达、提示窗和其他插件窗口不变。不会修改卫月布局文件。

`/vbm` 打开「Boss Mod 设置」。自动走位可在「AI与自动化 → AI配置 → 启用AI」查看。此开关控制 VBM Multibox，`/vbmai off` 和 `/vbmai on` 可关、开。雷达在「雷达与模块 → BOSS模块与雷达 → 启用雷达」单独设置，勾选「显示测试雷达与提示窗口」可预览。其他预设或 AutoDuty 也可能启用自动移动。

## 进岛卡在更新导航网格

针对 Sonar 仍在建索引时导航已开始更新的情况，先让 Sonar 完成启动，再加载 MappingTheRealm 和 BOCCHI。只限制一个网格线程仍出现卡死，已撤回该设置。其他卫月加载器可能并行启动，不能仅凭清单顺序判断初始化已完成。

1. 备份原插件目录及配置。若需从 2.0.0.5 回退，使用本机更新前的 2.0.0.2 和配套的 `pluginConfigs/MappingTheRealm/Navigation` 备份。保留原插件登记、移动偏好和之后新增的其他地图文件。避免在同一插件目录内并存两个版本。
2. 在本目录执行 `python3 navigation_boot.py` 只查看优先级。目标版本为 SonarPlugin 15.758.0.0、MappingTheRealm 2.0.0.2 或 2.0.0.6，以及 BOCCHI 5.1.0.2。默认数据目录是 `~/.xlcore_cn`，也可传 `--root`。
3. 游戏未运行时执行 `python3 navigation_boot.py apply`，只设置后两者的 `LoadPriority` 为 −100 和 −110。Sonar 维持 0。下次启动生效。`python3 navigation_boot.py restore` 将两个优先级还原为 0。工具不会安装插件、替换缓存或变更开关。优先级已自定义、版本或启动阶段不匹配时会中止。
4. 需要防止自动更新覆盖这组版本时，在 `apply` 后加 `--include-updates`。该选项按插件登记 ID 为导航和 BOCCHI 各加一项「不自动更新」，不改变全局策略。改动前请备份 `dalamudConfig.json`。只还原优先级可用 `restore`。若要清除两项例外、两者都改为继承全局设置，用 `restore --include-updates`。手动更新后需重新核对版本与优先级。
5. 下次正常登录后，可核对 `dalamud.log` 中 SonarPlugin 加载完成、MappingTheRealm 加载、BOCCHI 加载的先后关系，以及当前地图的 `Mesh for territory` 记录。

## 离线检查

`python3 -B -m unittest test_navigation_boot.py` 使用临时清单检查写入、还原、冲突和异常回退。以下检查使用本机安装的 DLL 和已有的北岛、南岛、幻境村缓存。需要 .NET 10 SDK，`DOTNET_X64` 指向 x64 版 `dotnet`，`DALAMUD_HOME` 指向 CharacterEntry 目录。

```bash
root="$HOME/.xlcore_cn"
export MTR_HOME="$root/installedPlugins/MappingTheRealm/2.0.0.6"  # 按实际安装版本填写
stage=$(mktemp -d)
dotnet build Tests/Navigation -c Release --artifacts-path "$stage/obj" -o "$stage/bin"
"$DOTNET_X64" "$stage/bin/Navigation.dll" "$root" "$DALAMUD_HOME"
```

检查调用卫月的清单解析器和排序器，读取 3 张地图的网格与跳跃数据，计算 8 段北岛步行路线。测试坐标在水晶旁可行走的地面，不包含传送。缺少地图或存在同一地图的多份缓存时检查会报错。若启用了自动更新保护，在检查命令末尾加 `--check-updates` 可让卫月类型解析这两条例外。该检查不启动游戏，无法覆盖真实场景重建和角色移动。

## 构建 BossMod 补丁

需 .NET 10 SDK 和 x64 .NET 10 运行时。将 `DALAMUD_HOME` 指向国服卫月库目录，`DOTNET_X64` 指向 x64 版 `dotnet`，`SQPACK` 指向国服客户端的 `game/sqpack`。描边使用[原有构建工具](../mac-compat/)，已有匹配的着色器时可设置 `STROKE_DIR` 直接复用。否则会在独立 Wine 环境编译。

```bash
export DALAMUD_HOME DOTNET_X64 SQPACK
stage=$(mktemp -d)
curl -fL https://github.com/44451516/ffxiv_bossmod/releases/download/v7.5.8.7/latest.zip -o "$stage/boss.zip"
curl -fL https://github.com/PunishXIV/MappingTheRealm/releases/download/2.0.0.2/latest.zip -o "$stage/mtr.zip"
./build.sh "$stage/update" "$stage/boss.zip" "$stage/mtr.zip"
```

构建脚本校验两个原始压缩包的 SHA-256。BossMod 主程序只改动雷达窗口的构造、绘制和相机更新三个方法，附加圆盘贴顶、下方提示、尺寸恢复与绘制队列检查。工具会复核原始指令、资源和符号，运行窗口、绘制队列、泽莲尼娅和永远之暗的离线测试。全部通过才会在 `update/ready/BossMod/` 生成八个增量文件。构建过程不会写入游戏或已安装插件。

可选的 [原生雷达测试](Tests/Radar/) 在独立的 Windows x64 或 Wine 环境中运行。将 `BossDir` 指向 `update/build/BossMod`，构建 `Tests/Radar`，将卫月的 `cimgui.dll` 复制到测试输出目录。用 Windows x64 .NET 10 运行 `Radar.dll`，依次传入卫月目录、暂存 BossMod 目录及国服 `game/sqpack` 的 Windows 路径。测试用罗普罗斯模块和模拟提示检查 334 × 393、351 × 446、429 × 532 三种尺寸的布局，检查圆形边框顶点及方形场地回退，不连接游戏。

## 安装与回退 BossMod

已装本仓库 1.0.0 至 1.0.3 的国服 7.5.8.7 时，只替换构建好的 `BossMod.dll`，保留已转换的 `DefaultRotationPresets.json`。首次从 7.5.8.5 升级时按下面的流程操作。

1. 备份 BossMod、配置和自定义预设。等脱战、停止移动后暂停正在使用导航的功能，记录原模式。
2. 停用 BossMod，把 `ready/BossMod/` 下的八个文件覆盖到原先登记的国服 7.5.8.5 目录，再启用。保留原目录和用户配置。卫月中确认实际版本为 7.5.8.7。
3. 保持导航插件版本不变。等当前地图网格可用后，恢复之前的活动模式。
4. 如需回退，暂停相关功能，停用对应插件并恢复备份版本。用户自定义预设位于 `pluginConfigs/BossMod/autorot/`。插件目录下的 `DefaultRotationPresets.json` 属于内置预设，首次加载会升级格式。

## 已知限制

- 在国服卫月 15.0.4.0 下，MappingTheRealm 2.0.0.2 和 2.0.0.5 的跨服选择窗口都有四个 `AddonWorldTravelSelect` 成员无法解析。工具逐项报告这四个成员，遇到其他受检接口缺失则停止。未实测跨服切换。
- 未加载 vnavmesh 时，BossMod 的自动生成地图功能会提示缺少 `vnavmesh.Query.Mesh.IsPointOnMesh`。原导航插件启用状态不变。新的加载顺序尚未实测进岛。
