# BOCCHI 营地巡逻 0.2.0

适配 [BOCCHI 5.0.0.0](https://github.com/OhKannaDuh/BOCCHI/releases/tag/5.0.0.0) 和卫月 API 15。需要 [MappingTheRealm](https://puni.sh/directory/knightmore/mappingtherealm)、vnavmesh 和配置好的战斗插件。

## 使用

进入新月岛后，在 `/bocchi` 的「刷怪」页开始。停止刷怪会结束跟随。

- **队员**跟随本小队队长。队长选中可攻击的怪物时，靠近并集火该目标。无有效敌人时只跟随，队长倒地或位置不明时等待。换队长后自动切换，成为队长或退队后恢复原逻辑。跟队时暂停自主选怪、营地换点和单独跑 CE。
- **单人或自己带队**沿用原逻辑。南部 X 36.5、Y 7.6 附近 112 米内，未选中固定刷怪点时可巡逻三个点。优先选同知见等级的怪，3.5 秒后放宽到低等级，连续 10 秒没目标则换点。开启 CE 后沿用原来的往返逻辑。
- 跟随仅接管刷怪模式。战斗沿用原技能循环，BossMod 的刷怪预设仅临时禁止换目标，停止时撤销。主线任务由 QST 单独处理。

## 构建与回滚

1. 使用 .NET 10 SDK。把原版 5.0.0.0 解压为本目录的 `live`，或建立同名目录链接。把卫月的 `Mono.Cecil.dll` 复制到本目录。补丁会校验原版三个 DLL 的摘要，不可叠加构建。
2. 设置 `DalamudLibPath` 指向含 `Dalamud.dll` 的目录。默认使用 `~/.xlcore_cn/dalamud-local/15.0.4.0-character-entry`。Apple Silicon 另设 `X64_DOTNET` 指向 x64 版 dotnet。执行 `bash build.sh`。
3. 测试通过后备份插件和配置。只在 BOCCHI 停用期间复制 `staged` 中的 `BOCCHI.Common.dll`、`BOCCHI.MobFarmer.dll` 和 `BOCCHI.Automator.dll`，然后启用插件。已有 0.1.0 的用户可保留配置。回滚时停用插件并恢复备份。

模拟检查覆盖队长换怪、释放目标、退队和导航中断。真实地形、队长目标同步延迟和实战走位仍需在组队时确认。使用第三方自动化存在账号风险。
