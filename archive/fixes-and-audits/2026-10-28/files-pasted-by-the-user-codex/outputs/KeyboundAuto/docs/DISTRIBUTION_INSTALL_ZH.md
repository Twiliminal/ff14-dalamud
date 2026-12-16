# KeyboundAuto 0.2.4 安装说明

作者：**踢嗷嗷**  
**狒山词霸！魔光键影自动打字！**

本包通过 Dalamud 的本地开发插件路径安装。先解压，再登记 DLL；不要把 ZIP 地址填进“自定义插件仓库”，也不是将 ZIP 直接导入插件安装器。

## 适用环境

- Windows x64 的 FFXIV / Dalamud **API 15**，使用宿主配套的 **.NET 10** 运行时；安装本包不需要 .NET SDK。
- macOS 使用运行 Windows 游戏的 Wine 启动器，且该启动器已正常加载 API 15 Dalamud。Mac 也加载同一份 Windows x64 DLL。
- 当前玩法来自国服 Key King 1.0.1.5，使用中文按钮及“报名登记员”等名称。参考宿主为国服客户端 `2026.10.06.0000.0000`、Dalamud `15.0.3.8`。国际服、其他补丁和原生 Windows 游戏尚未完成实机验收。

0.2.4沿用直接迁入的来源插件玩法，不需要 `profile.json`、KnownSchema、逐字校准或手工导出数据。代码没有按上述客户端版本做强制锁定；这不代表其他版本已验证兼容。英文说明包只改变插件列表简介，不增加英文客户端适配。

0.2.4保留无Pause按钮的四页界面：“控制”“UI 数据探测”“跨平台诊断”“日志与导出”，包含 UI 数据探测、诊断、日志及本机 JSON 导出。观察与诊断为独立的只读功能，不参与选词、打字或提交流程；正常使用不需要手动采集或导出。

## 解压后保留这些文件

```text
KeyboundAuto.dll
KeyboundAuto.Core.dll
KeyboundAuto.json
KeyboundAuto.deps.json
images/
  icon.png
```

四个主文件保持同目录，图标保留 `images/icon.png` 相对路径。`KeyboundAuto.json` 是插件清单，不是个人设置，不要删除。不需要另外复制 Dalamud、FFXIVClientStructs 或游戏文件。分发包不需要账号参数、个人配置、游戏日志、诊断导出或调试 PDB。

## Windows 安装

1. 将整个包解压到固定英文路径，例如 `C:\FF14Plugins\KeyboundAuto\`，确认其中直接存在 `KeyboundAuto.dll`。
2. 正常通过已启用 Dalamud 的启动器进入游戏。
3. 输入 `/xlsettings`，打开 **Experimental（实验性）→ Dev Plugin Locations**。
4. 添加完整路径 `C:\FF14Plugins\KeyboundAuto\KeyboundAuto.dll`，点击添加按钮，勾选该条目的 **Enabled**，保存设置。这里填 DLL 文件，不是文件夹。
5. 输入 `/xlenableplugin KeyboundAuto`；也可在 `/xlplugins` 的开发插件列表启用 KeyboundAuto。
6. 输入 `/keyboundauto`，确认设置窗口版本为 **0.2.4**。

## macOS / Wine 安装

1. 将整个包解压到固定英文目录，例如自己用户目录下的 `FF14Plugins/KeyboundAuto/`。不要只把 DLL 从压缩包拖出来。
2. 使用已经能运行游戏与 Dalamud API 15 的 Wine 启动器进入游戏。
3. 输入 `/xlsettings`，进入 **Experimental → Dev Plugin Locations**，使用文件选择按钮找到 `KeyboundAuto.dll`。选择的是这个游戏所用 Wine 环境能够访问的路径。
4. 若该 Wine 环境的 `Z:` 映射到 macOS 根目录，可使用 `Z:\Users\<你的Mac账户名>\FF14Plugins\KeyboundAuto\KeyboundAuto.dll`。把占位文字替换为自己的账户名；映射不同时，以文件选择器实际显示的路径为准。
5. 添加后勾选 **Enabled** 并保存，再输入 `/xlenableplugin KeyboundAuto`，随后用 `/keyboundauto` 打开设置，确认 **0.2.4**。

## 开始、停止和附加开关

先停用仍在运行的 Key King，避免两套插件同时输入。KeyboundAuto 也会请求停用它，并在它仍加载时暂停自身更新。

每次加载时“启用打字辅助”默认关闭；进入魔光键影后，在 `/keyboundauto` 窗口勾选该项，或使用 `/keyboundauto start`。整词间隔与浮动在同一窗口设置。

在“控制”页点击“NPC 交互确认键：<当前键>（点击设置）”，再按下与自己游戏中确认/交互绑定相同的单键，即识别并保存；默认小键盘0。不支持Ctrl/Alt/Shift组合。插件不自动读取绑定，也不修改游戏快捷键。按Esc、失去焦点、关闭窗口或切换页签会取消设置，原键不变。

等待设置按键期间，插件暂停自身发键，避免自动Num0或Enter被录成新键；结束后立即恢复，功能开关的配置值不变。该设置仅影响NPC交互，打字Enter、申请、出发、退本及防暂离保持原流程。

“自动排本”和“防暂离”是独立开关。新配置的自动排本默认关闭；防暂离继承原版默认开启，每45秒发送一次 Ctrl。自动排本会申请参加、确认提示、出发和退出结果页。请按需设置这两个开关；防暂离不保证避免任务搜索器处罚。

`/keyboundauto stop`只停止打字，附加开关仍按其设置工作。要停止插件全部动作，关闭三个开关，或使用 `/xldisableplugin KeyboundAuto`。

## 更新与排查

- 更新前用 `/xldisableplugin KeyboundAuto` 卸载，将新包的五项运行文件覆盖到原位置，再启用。保留自己的插件配置；不要导入他人的配置文件。
- 找不到插件：检查 DLL 完整路径、Enabled、保存按钮及同目录的清单。保存开发路径只是登记，仍需启用。
- 版本或作者简介仍旧：在 `/xlplugins` 中将插件关闭再开启。图标仍旧时，可用 `/xldev → Plugins → Clear cached images/icons` 清理图标缓存。
- 加载失败：核对宿主是否 API 15，并检查自己的 Dalamud 插件日志；不要通过更改 API 数字强行绕过不兼容。

来源为用户提供、并确认原版好用的 Key King 1.0.1.5（原作者字段 `tynia`）。静态核对范围为13个玩法方法保持原样；`HandleAutoDuty`仅有一处NPC交互按键替换为配置值，`OnFrameworkUpdate`仅增加一处按键设置期间暂停发键的guard。规范化这两处后，全部15个方法与0.2.2基线一致。源码一致性和离线检查不等同于完整游戏实测，本版尚未据此宣称自动完成一局；请以自己环境中的实际运行结果为准。
