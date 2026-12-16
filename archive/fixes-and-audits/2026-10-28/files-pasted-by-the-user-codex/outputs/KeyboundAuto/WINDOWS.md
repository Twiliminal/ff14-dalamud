# Windows 构建与加载

代码目标是 Windows x64 Dalamud / .NET10，也由 Mac 的 Wine Windows x64 宿主使用。本次没有可用的原生 Windows FFXIV 客户端；以下是可复用的构建与验收路径，不是已完成的 Windows 实测报告。

1. 安装 .NET10 SDK。先用启动器日志确认国服或国际服的实际 Dalamud API和程序集版本；本工程采用API15。新API需要基于对应SDK重新编译并验证。
2. 在 PowerShell 设置 `$env:DALAMUD_HOME = '实际正在使用的 Dalamud 程序集目录'`，例如该目录应有 `Dalamud.dll`、`FFXIVClientStructs.dll`、`Dalamud.Bindings.ImGui.dll`。
3. 在工程根目录执行 `powershell -File scripts/build.ps1`；脚本构建完整solution，运行全部控制台测试，再生成dist。HostCheck为单独的依赖检查。
4. 把dist中的DLL、manifest、deps放在同一开发目录。输入 `/xlsettings`，进入 `Experimental（实验性）→ Dev Plugin Locations`，添加完整的 Windows DLL 路径，点击“+”并保存设置。执行 `/xlenableplugin KeyboundAuto` 启用，或在 `/xlplugins` 的开发插件列表加载；用 `/keyboundauto` 打开 ImGui 窗口。
5. 按[实机验收步骤](docs/REAL_CLIENT_TESTS.md)分别验证生命周期、目标/反馈、大小写/标点/Unicode、焦点、取消和结算。

0.2.0主流程使用整词缓冲写入和Enter消息，不需要逐字校准或profile。Windows仍需核验实际游戏版本、程序集指纹、输入焦点与窗口消息接收；本机国服Mac/Wine来源插件的成功不等同原生Windows已实测。本插件不申请管理员权限，不发送后台输入，不安装系统键盘驱动。
