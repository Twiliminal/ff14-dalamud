# RAZER驱动

适用于 **Razer Tartarus V2 Pro（RZ07-0552，USB `1532:02eb`）**。整合版包含 OpenJoystickDriver 作为虚拟手柄组件，默认显示 FF14 模拟左摇杆。命令行工具另附方向键和 WASD 配置。[诊断与参考](诊断与参考.md)

## 打开应用

在「访达 → 应用程序」双击 **RAZER驱动**，也可从菜单栏的手柄图标打开。左栏按 Tartarus 和 Naga 分组，右侧显示当前设置。使用系统窗口左上角红色按钮或 ⌘W 可关闭窗口，菜单栏服务继续运行。

窗口底部的「应用所有」会一次提交所有页面留下的修改。切换页面会保留草稿。一次提交中遇到未连接设备或配置冲突时，其他项目可继续应用。点「应用结果」查看每项结果，未应用的项目保留为草稿。改变摇杆输出或写入设备板载时，面板会先显示一份确认。

- **摇杆**页可从菜单栏直达，集中显示设备连接、后台手柄服务、虚拟 Xbox 手柄和当前配置。拔插同一台 V2 Pro 后，后台自动检查新会话。若 Mac 已发布手柄，但同一个正在运行的 FF14 Wine 会话连续两次都确认漏认，且后台服务只管理这台 V2 Pro，控制面板会重启一次手柄服务并再核对。「恢复手柄」保留为手动入口。
- **方向键**输出 ↑↓←→。选好输出模式后点「应用所有」。需要时先在「系统设置 → 隐私与安全性 → 辅助功能」允许本 App 发送键盘事件，再回面板应用。两个输出共用 V2 Pro 的摇杆接口，切换前会核对原驱动的状态。若显示等待摇杆回中，轻推一次再松手。 [Apple 辅助功能授权说明](https://support.apple.com/zh-cn/guide/mac-help/mh43185/mac)
- **登录启动**开关管理整合版的入口。使用 FF14 模拟左摇杆时，RAZER驱动接入已运行的手柄服务，服务未运行时启动应用包内的组件。组件保留上游签名和既有配置。组件版本为 OpenJoystickDriver 0.6.0-alpha.3（MPL-2.0）。[OpenJoystickDriver 源码](https://gitlab.com/xte/openjoystickdriver/OpenJoystickDriver)
- 在本机配置中，**Tartarus FF14 左摇杆**只映射两条轴，使用 10% 每轴死区和 `EaseOut`。已导出 [OJD 左摇杆配置备份](Profiles/Tartarus%20FF14%20左摇杆.ojdprofile.plist)，日常使用无需导入。当前使用按型号生效的 `GameControllerCompatible`，适用于更换 USB 口。 [OpenJoystickDriver 命令与配置说明](https://github.com/xsyetopz/OpenJoystickDriver/blob/0.6.0-alpha.3/wiki/Command-Reference.md)

### 灯光

选择「Tartarus V2 Pro → 灯光」读取当前设备亮度。亮度、关灯、静态颜色、单色呼吸、光谱循环和双向波浪可一起应用。App 在本机按设备保存最后应用的灯光。设备重连、Mac 唤醒或 App 启动后，会为同一台设备恢复，关闭窗口后后台继续处理。首次使用此功能时，先用新版应用一次想保留的灯光。 [OpenRazer 的 RZ07-0552 协议记录](https://github.com/openrazer/openrazer/pull/2980)

选择静态颜色时，可显式勾选「写入首个板载灯光槽（实验）」并确认。该选项只写静态 RGB，其他板载档位可能保持自己的灯光。板载指令跨断电保留仍待本机验证。雷蛇将绿色出厂档标为不可修改。Tartarus 的 Mac 改键和分层仍由 Karabiner-Elements 保存在本机。 [雷蛇产品 FAQ](https://www.razer.com/gaming-keypads/razer-tartarus-v2-pro)

### 按键设置

1. 选择「Tartarus V2 Pro → 主键」编辑主键 01–27，或选择「Naga V2 HyperSpeed → Mac 改键」。Naga 的蓝牙与 2.4 GHz 连接各自保存按键规则。
2. 在按键所在行点「设置」。可设为键盘键、修饰键组合、鼠标键、滚动、媒体键、按住切层、按一下切层或禁用。先在基础层给某个键设定切层动作，再编辑相应层的其他按键。
3. 「应用到 Mac」写入当前 Karabiner 配置。可用「保存配置」另存为 JSON，「打开配置」读取后再应用。移除草稿中的一条规则，再点「应用到 Mac」，该按键恢复原功能。

Naga 提供 12 个默认拇指键、右键和滚轮按压。已有板载改键时，可用「识别按键」捕捉当前输入，可能需要在系统设置中授权本 App 的「输入监控」。蓝牙的鼠标与键盘事件来自同一个设备接口。若 Karabiner 默认忽略该接口，面板会提供「启用这只鼠标」。启用可能改变游戏识别的鼠标，面板可恢复此前设置。左键保留原有用途。[OpenNaga 的蓝牙输入验证](https://github.com/Zer0codestuff/OpenNaga/blob/422d9c02d0e21bff377d83bf05c89b1dfe1ddde2/Documentation/verification-2026-10-30.md) · [Karabiner 的鼠标设置](https://karabiner-elements.pqrs.org/docs/help/how-to/mouse-button/)

### Tartarus 侧键与摇杆按压

侧键 A 的按下和松开已有原始报文记录，可设置附加键。B/C 会由设备自行切换板载档位。应用在「侧键与按压」中按各键观察并确认档位报文后，才对已识别档位发送附加键。摇杆按压的入口通过现有 OpenJoystickDriver 只读物理事件检查；捕获完整按下、松开后才开放绑定。本机既有记录未取得可识别的按压，仍待实物确认。新增按键默认为空。

### Naga 滚轮倾斜、性能与板载配置

- 「滚轮倾斜」可为左倾和右倾各加一个快捷键，保留原有横向滚动。可单独启用或关闭。
- 「性能」在 2.4 GHz USB 接收器上读取和设置 DPI 与回报率。应用写后读回确认。蓝牙状态和可读到的电量显示在左栏。
- 「板载配置」也需要 2.4 GHz。读到当前配置后可修改左右倾、DPI 加减和鼠标其他按键。点击「写入鼠标」才提交。应用记录原配置、写入并读回，可从备份恢复本应用修改过的按键。左键保留用于点击。当前 Mac 的 Naga 已用蓝牙识别，USB 接收器板载写入尚未本机实测。 [OpenNaga 的同型号板载验证](https://github.com/Zer0codestuff/OpenNaga/blob/422d9c02d0e21bff377d83bf05c89b1dfe1ddde2/Documentation/verification-2026-10-21.md)
- Naga V2 HyperSpeed 的机身灯用于连接、DPI 和低电量提示。 [雷蛇产品 FAQ](https://www.razer.com/gaming-mice/razer-naga-v2-hyperspeed)

## 命令行选项

先释放正在使用的 V2 Pro 摇杆接口，再从终端进入 `TartarusMac` 文件夹并选择配置。控制面板可协助在模拟摇杆与方向键之间交接。随附可执行文件是 Apple Silicon 版本。运行摇杆无需 `sudo`。

```sh
./tartarus run Profiles/arrows.json
./tartarus run Profiles/wasd.json
```

每次只运行一份转换实例。命令行实例可在对应终端窗口按 `Ctrl+C` 停止。

## 修改和保存配置

```sh
./tartarus save-default 我的方向键.json
./tartarus save-default 我的WASD.json --wasd
./tartarus validate 我的WASD.json
./tartarus save 我的WASD.json 游戏配置.json
./tartarus run 游戏配置.json --trace
```

用文本编辑器修改 JSON。`profile.joystick.output` 接受 `arrows` 或 `wasd`。默认 `deadZone` 为 `0.35`，`hysteresis` 为 `0.09`，进入方向时阈值为 35%，回中释放时为 26%。`diagonals: true` 时斜向同时保持两键，设为 `false` 时使用四方向。随附配置的 `stickSource: "right"` 和 `stickOrientation: "local"` 对应本机实测的轴和方向。设备内设置发生变化时，先用 `capture` 复查原始轴。

`save` 会校验并写入本地 JSON，已有同名文件会受到保护。确认要替换时才使用 `save 来源.json 目标.json --replace`。用 `--dry-run` 可单独核对 `DOWN/UP` 计划输出。`--trace` 在正常发送事件的同时显示日志。

## 从命令行导出 Tartarus 的 Karabiner 规则

`Profiles/remap-example.json` 包含四种绑定示例。反引号改为 `Escape`，`Tab` 改为 `Shift+1`，按住 `Caps Lock` 进入 `skills` 层，按 `5` 切换该层。该层把 `Q` 和 `E` 分别映射为 `F1` 和 `F2`。用 `./tartarus keys` 查看 `key:` 输入名称及可用键名。

本机曾由 Karabiner 独占 `IF2` 键盘。临时释放后，原生工具申请独占仍返回 `0xe00002c1`（权限不足）。本机的键盘改键走 Karabiner-Elements。摇杆可单独运行 `arrows.json` 或 `wasd.json`。如果希望同一份 JSON 同时保存两者，导出键盘规则后用 `./tartarus run 我的配置.json --stick-only` 读取摇杆设置。

1. 在 Karabiner-Elements 的 **Devices** 中为 **Razer Tartarus V2 Pro** 的键盘开启 **Modify events**。
2. 将随附的 `Profiles/remap-example.karabiner.json` 复制到 Karabiner 的规则目录，或为自定义配置重新导出。

   ```sh
   mkdir -p "$HOME/.config/karabiner/assets/complex_modifications"
   ./tartarus export-karabiner Profiles/remap-example.json \
     "$HOME/.config/karabiner/assets/complex_modifications/tartarus-v2-pro.json"
   ```

3. 打开 **Complex Modifications → Add predefined rule**，启用刚导入的 V2 Pro 规则。导出的设备条件将规则应用于 `1532:02eb`。恢复原键时可在 **Complex Modifications** 停用相应规则。 [Karabiner 规则目录与启用方法](https://karabiner-elements.pqrs.org/docs/json/location/)

导出支持普通改键、修饰键加一个普通键的组合、按住生效的层和按键切换的层。四种类型已用临时规则在本机文本窗口验证。键盘映射在游戏中的效果及分层时拔插仍待验证。Karabiner 输出保留物理按住和松开时机，系统仍可按自身设定重复字符。Karabiner 和摇杆输出各自管理按键状态，两边同时输出同一个键尚未进行实机验收。[诊断与参考](诊断与参考.md)

## 实机检查与源码构建

| 命令 | 用途 |
| --- | --- |
| `./tartarus scan` | 枚举 V2 Pro 的 USB 接口、端点和 HID 集合 |
| `./tartarus capture --raw --seconds 45` | 采集 45 秒摇杆与 HID 事件，包含原始报文 |
| `./tartarus capture --hid-only --seconds 45` | 仅查看 HID 输入 |
| `./tartarus permissions --request` | 请求并显示「输入监控」及「辅助功能」权限状态 |
| `./tartarus run Profiles/arrows.json --dry-run` | 只查看摇杆将产生的按键和松键事件 |

真实方向键或 WASD 发送需要「辅助功能」。HID 采集和原生键盘读取使用「输入监控」。`capture` 只筛选目标型号。需要检查重复输入或键卡住时，可以运行 `--trace` 对照每次推杆和回中对应的 `DOWN/UP`，再到游戏内核对移动实际停止。

如需从源码重建，在 `TartarusMac` 文件夹使用 Xcode Command Line Tools 中的 Swift 5.9 或更高版本。

```sh
swift test
swift build -c release
cp "$(swift build -c release --show-bin-path)/tartarus" ./tartarus
```

如需重建应用包，运行 `scripts/package-app.sh /目标目录/RAZER驱动.app`。本地重新签名后，macOS 可能要求重新授权辅助功能。

随包的 Wine 只读探针源代码和预编译文件位于 `scripts/wine-probe`。探针复用这台 Mac 已运行的国服 FF14/Wine 会话与现有 .NET 运行时。同一游戏进程、相同 Wine 环境和确定的手柄缺失结果，是自动重启 OJD 的必要条件。
