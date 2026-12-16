# 0.2.2 独立Wine检查

主DLL `7b4058ecbedbf2ea9280451cc4e26e0009fe61fc612debebe58647f0252e8461`，MVID `76436784-d5f6-496e-904d-9bf0d802a622`；118个托管类型和实际API15依赖解析成功。保留的框架/边界用例共490项通过。没有构造插件或发送游戏输入；原玩法方法另外做了15段源码一致核对。详见[本次Wine输出](evidence/wine-host-and-tests-0.2.2.txt)。

---

# 0.2.1 历史独立Wine Windows CLR检查

主DLL SHA-256 `cf72684b515162a5d8b7959e9c5305f9192d2a649e3a236cced72185a2702431`，MVID `83e93468-ce59-4a4c-a792-9e2032b617db`。131个托管类型及实际宿主依赖解析成功，新增真实SDK字段布局检查4/4通过，Wine15套共487项通过；未构造插件或访问游戏/发送按键。原始输出：[本次记录](evidence/wine-host-and-tests-0.2.1.txt)。

---

# 0.2.0 历史独立Wine Windows CLR检查

2026-10-29（Asia/Shanghai），在本机Wine10.0/Windows x64 .NET10.0.1中解析KeyboundAuto0.2.0.0，130个托管类型、IDalamudPlugin接口及Dalamud15.0.3.8、ClientStructs7.57.0.9472、InteropGenerator.Runtime依赖均成功。

主DLL SHA-256：`8d59551c0df5248a24822734d5a9e99f2697a052d43d715fabf4762314b85e4f`；MVID：`4d1b7ba4-22e0-40d3-b36e-369b72fa1221`。14套测试483项通过，其中23项Memory只读独立进程自有页；其余为托管逻辑、记录回放或fake原生边界。完整输出见[本次Wine记录](evidence/wine-host-and-tests-0.2.0.txt)，Mac460项见[本次Mac记录](evidence/mac-build-0.2.0.txt)。没有构造Plugin或执行游戏UI/按键；这项检查不能证明移植版的游戏内自动输入已经通过。

复现命令仍为`KEYBOUND_RUN_FAKE_TESTS=1 bash scripts/verify-wine-host.sh`，先设置本机原生`KEYBOUND_DOTNET`与当前`DALAMUD_HOME`。不启动游戏、不控制Wine服务、不更改用户prefix/网络。

---

# 0.1.2 历史独立Wine Windows CLR检查

2026-10-29（Asia/Shanghai），使用已有Wine10.0及Windows x64 .NET10.0.1检查最终0.1.2.0插件，104个托管类型和依赖解析成功。SHA-256：`97574c0b7c678df41127f9dc0e60394b480075c3e046a0ff494780d20f1c719d`；MVID：`43607fbb-fdd2-4414-af94-473d748c3c4a`。

十一套检查依次通过56、50、65、16、30、29、36、16、62、51、23项，共434项。除Memory只访问独立测试进程自有页外，均为逻辑、样本回放或fake native检查；无真实键盘事件。HostCheck只解析插件元数据与依赖，不调用插件构造函数、服务注入、UI或游戏函数。

完整原始输出见[本次Wine记录](evidence/wine-host-and-tests-0.1.2.txt)。Mac构建的411项结果及明确跳过的Memory见[本次Mac记录](evidence/mac-build-0.1.2.txt)。它们不证明0.1.2游戏内加载、Raw/Evaluated缓冲语义、自动保存或程序输入接受；游戏日志最后确认加载的是0.1.1。

重现命令仍为`KEYBOUND_RUN_FAKE_TESTS=1 bash scripts/verify-wine-host.sh`，先设置已有Mac原生SDK的`KEYBOUND_DOTNET`路径。脚本只为独立检查子进程设置Wine环境，不修改游戏、prefix、启动器或网络。旧版本和首次缺少环境参数的诊断保留在下方。

---

# 0.1.1 历史独立 Wine Windows CLR 检查

使用已有Wine10.0与Windows x64 .NET10.0.1，对当前dist验证通过。插件0.1.1.0，66个类型解析；SHA-256 `eb31c5346da0b604b98409f86c4ddb8fc6059e160ff729c49c0628d2a050f6ba`。五套测试结果为56/56、50/50、65/65、16/16、23/23。所有原始输出见[本次记录](evidence/wine-host-and-tests-0.1.1.txt)。这不是游戏内新版实例化或输入接受验证。

重现命令仍为 `KEYBOUND_RUN_FAKE_TESTS=1 bash scripts/verify-wine-host.sh`（先设置Mac原生 `KEYBOUND_DOTNET`）。不启动或控制游戏，不发送键盘输入；Memory只读独立测试进程自有页。

---

# 0.1.0 历史独立 Wine Windows CLR 检查

2026-10-28（Asia/Shanghai）对最终 `dist/KeyboundAuto.dll` 验证。Wine10.0 内的独立 Windows x64 .NET10.0.1 进程解析了插件的53个托管类型、IDalamudPlugin接口、Dalamud15.0.3.8及ClientStructs7.57.0.9472依赖。没有调用插件构造函数、服务注入、游戏函数或真实键盘输入。

最终插件 SHA-256：`cd3a57da5e4416ce638dc672928e0ba45c5cb02bc74f4430027a5c4d8c7d7427`。MVID：`0042dcaf-47aa-40d8-8ddf-f47ef709d3d7`。

同一次Windows CLR检查：Core56/56、Input50/50、Reading65/65、Memory23/23。前三套使用模拟目标或原生边界；Memory只操作该测试进程自己分配的页面。Mac专用平台断言在Mac运行验证，Wine不会覆盖其平台分支。

完整输出见 [wine-host-and-tests.txt](evidence/wine-host-and-tests.txt)，Mac构建见 [mac-build.txt](evidence/mac-build.txt)。这些成功结果不证明Dalamud实际加载、GUI显示、真实Addon语义或游戏接受字符。

## 重现

在工程根目录使用已有Mac原生SDK设置 `KEYBOUND_DOTNET`，执行：

```bash
KEYBOUND_RUN_FAKE_TESTS=1 bash scripts/verify-wine-host.sh
```

脚本默认使用本机已有Wine、prefix、Windows dotnet与dist，不启动游戏、不控制Wine服务。可以通过 `KEYBOUND_WINE`、`KEYBOUND_WINEPREFIX`、`KEYBOUND_WINDOWS_DOTNET`、`DALAMUD_HOME` 选择已安装的宿主；路径转换要求实际 `Z:` 映射 `/`。HostCheck只加载托管类型元数据，拒绝含module initializer的插件，不实例化Plugin。

最初仅提供prefix的独立Wine调用在进入harness前以 `Floating point exception: 8` 退出。匹配本机现有启动器的 `WINEESYNC=1`、`WINEMSYNC=1`、`DOTNET_EnableWriteXorExecute=0`、`WINEDLLOVERRIDES` 子进程环境后成功；没有隔离单个参数的因果关系。环境只作用于测试子进程，没有改用户shell、注册表、prefix、启动器或网络。
