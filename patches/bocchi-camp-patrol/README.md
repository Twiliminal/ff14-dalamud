# BOCCHI 营地巡逻 0.1.0

仅适用于国服南征之章、BOCCHI 5.0.0.0 原版。补丁依赖特定方法和指令偏移，不能重复应用。请先备份原插件和配置。

1. 在 Mac 安装 .NET 10 SDK，准备 Mono.Cecil.dll 放在本目录。将原版插件目录链接为 live。卫月依赖位置见 patch 和 verify。
2. 执行 `bash build.sh`。Apple Silicon 上通过 X64_DOTNET 指定用于验证的 x64 dotnet 路径。
3. 测试全部通过后，禁用插件，把 staged 下三个 BOCCHI DLL 复制到插件目录。将 MobFarmerConfig.MaxEuclideanDistance 设为 100，清空 Spots，启用 AutomatorConfig.ShouldDoCriticalEncounters，关闭 ShouldDoFates 和 EnableAutomaticTreasureHuntDuringIllegalMode。重新加载插件。
4. 在南部坐标 (750, 67, -695) 附近 112 米内启动刷怪。插件等待同级怪 3.5 秒后允许低级怪，连续 10 秒无目标则轮换三个点。巡逻会额外选择名单之外的已知普通怪。知识等级读取失败时使用 MaxMobLevel。CE 使用原生违规模式，结束后尝试返回。手动停止可取消。

模拟测试未覆盖真实地形、怪物刷新、CE 报名和插件冲突。巡逻点集中，检测范围重叠，升级后附近不保证有同级怪。自动化存在账号风险。回滚时禁用插件并恢复备份。
