# KeyboundAuto 0.2.4 — 狒山词霸

作者：**踢嗷嗷**。中文说明：**狒山词霸！魔光键影自动打字！**

英文说明：**FFXIV Wordmaster! Auto-typing for Keybound Brawler!**

按用户要求，0.2.4沿用0.2.2直接迁入的Key King 1.0.1.5玩法代码，来源原版已由用户确认好用。打字、选词、申请、出发和退本沿用原始流程。核对范围为13个玩法方法保持原样；`HandleAutoDuty`仅将NPC交互的一处固定按键参数替换为配置值，`OnFrameworkUpdate`仅增加按键设置期间暂停发键的一处guard。规范化这两处后，全部15个方法与0.2.2基线一致。来源核对另对插件日志名称及两套插件互斥入口作规范化，见[核对记录](docs/evidence/direct-keyking-source-verification.json)。

## 使用

在`/xlplugins`列表将KeyboundAuto关闭再开启，打开`/keyboundauto`，标题应显示0.2.4。在“控制”页勾选“启用打字辅助”，按需设置“自动排本”和“防暂离”。保留原版整词间隔与浮动设置；旧KeyboundAuto配置里的1824毫秒、25%等值会通过属性别名读取，不需要重新填写。

加载时打字默认关闭。若Key King仍加载，新插件会请求卫月先停用它；两套插件不会同时执行。命令包括`/keyboundauto start`、`stop`、`resume`。这里stop只关闭打字，原版附加功能按各自开关运行。

0.2.4在“控制”页提供“NPC 交互确认键：<当前键>（点击设置）”，默认小键盘0。点击后按下与自己游戏中确认/交互绑定相同的单键，即识别并保存；插件不自动读取绑定，也不修改游戏快捷键。不支持Ctrl/Alt/Shift组合。按Esc、失去焦点、关闭窗口或切换页签会取消设置，原键保持不变。

等待设置按键期间，插件暂停自身发键，避免自动Num0或Enter被录成新键；结束后立即恢复，三个功能开关的配置值不变。该设置仅替换NPC交互的按键，打字Enter、申请、出发、退本及防暂离保持原流程。

无需profile、逐字校准或手工采集。

0.2.4保留“控制 / UI 数据探测 / 跨平台诊断 / 日志与导出”四页界面，控制页不提供Pause按钮。控制页保留原版开关和间隔设置；UI 数据探测、跨平台诊断、日志及本机JSON导出由独立只读观察模块提供，不参与选词、打字或提交流程。正常使用无需手动采集或导出。

## 直接迁入的实现

- `src/KeyboundAuto/Plugin.cs`：原版整词时序、Raw/Evaluated写入、Enter窗口消息、报名与出发、结果退出。
- `Configuration.cs`、`Service.cs`：原版设置和服务，适配本插件名称及旧设置名；`ConfigWindow.cs`保留原版控制项并恢复四页界面。
- 调整范围为插件身份、命令入口、加载时关闭打字、原插件互斥、旧设置别名，以及作者/简介/图标；移除原捐赠按钮。0.2.4另增加手动NPC交互确认键；13个玩法方法原样保留，另两处仅为`HandleAutoDuty`的配置按键替换与`OnFrameworkUpdate`的设置期间暂停guard。

原版使用固定的150/100/300毫秒流程和1毫秒按键间隔，不等待服务端命中ACK。定期Ctrl是原版防暂离动作，不保证免除任务搜索器处罚。本轮没有添加“防惩罚”功能。

旧`Automation`、`Core/WordAutomation`、`Input/KeyboundGameInput`控制器留作开发参考，不进入0.2.4玩法路径。旧`UI/MainWindow.cs`仍排除编译，当前四页由`ConfigWindow.cs`提供；只读探测与诊断已接入。静态方法一致性和既有离线测试不等同新版完整游戏实测，尚不能据此宣称已自动完成一局。

## 构建与安装

目标仍为Dalamud API15、.NET10、Windows x64；本机macOS通过Wine运行同一DLL。源码通过Mac原生SDK构建，无需Windows虚拟机。构建方式见[Mac说明](MACOS.md)、[Windows说明](WINDOWS.md)。

发给他人安装可使用[中文安装包](../KeyboundAuto-v0.2.4-安装包.zip)或[英文简介安装包](../KeyboundAuto-v0.2.4-English-description.zip)。先解压，再通过`/xlsettings → Experimental → Dev Plugin Locations`登记完整DLL路径、勾选Enabled并保存，随后执行`/xlenableplugin KeyboundAuto`。详细步骤见[中文安装说明](docs/DISTRIBUTION_INSTALL_ZH.md)和[English installation guide](docs/DISTRIBUTION_INSTALL_EN.md)；ZIP不是直接导入安装器的格式。

安装需保留以下相对路径：

```text
KeyboundAuto.dll
KeyboundAuto.Core.dll
KeyboundAuto.json
KeyboundAuto.deps.json
images/icon.png
```

作者/简介由manifest加载；在`/xlplugins`列表关再开可刷新。图标若仍缓存旧值，可用`/xldev → Plugins → Clear cached images/icons`。

英文说明包仅替换列表简介，不改变游戏适配范围或界面语言。

## 来源与图标

来源为用户提供并实际确认好用的Key King 1.0.1.5，作者字段tynia，原DLL SHA-256为`7a399e33e13257544f91df2e2aa1945ebebd1ddab8e6fa127aa11eb3bb4e36e1`。保留来源说明，未把原玩法代码称为独立原创。详见[迁入记录](docs/KEYKING_WORKFLOW.md)、[实际构建记录](docs/BUILD_TEST_RESULTS.md)。

[图标](assets/icon-256.png)由内置image_gen生成，[原图](assets/icon-master.png)和[完整提示词](assets/icon-prompt.txt)一并保留。
