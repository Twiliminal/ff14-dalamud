# 0.2.2 直接迁入版

2026-10-29（Asia/Shanghai）。用户在0.2.1实际使用仍未发字，并明确要求直接复制来源插件。因此本版已将生产入口替换为提供的KeyKing四个C#源文件，直接使用原整词、按键、申请、出发及退本方法。15个关键方法经身份/日志规范化逐段对比一致，见[源码核对](evidence/direct-keyking-source-verification.json)。自制的WordFill/AutoDuty/Input控制器不进入生产路径，旧UI已从编译项移除。

外围调整只有身份/命令、启动关闭打字、来源插件互斥、旧设置别名、作者/简介/图标及移除原捐赠按钮。作者踢嗷嗷；中文简介“狒山词霸！魔光键影自动打字！”。英文说明包只替换插件列表文案。

Mac构建0警告0错误，保留开发框架检查467项通过；Wine检查490项通过（含23项自有内存页）。这些旧框架用例不证明本版原代码流程已完成一局。构造前HostCheck解析118个托管类型和实际宿主依赖成功；没有执行插件构造或游戏按键。

主DLL SHA-256：`7b4058ecbedbf2ea9280451cc4e26e0009fe61fc612debebe58647f0252e8461`；MVID：`76436784-d5f6-496e-904d-9bf0d802a622`。原始输出：[Mac](evidence/mac-build-0.2.2.txt)、[Wine](evidence/wine-host-and-tests-0.2.2.txt)。包与安装目录5个相对路径均逐字节核对，保留0.2.1备份。

本版本保留来源Ctrl防暂离与自动排本行为，未添加或证明防任务搜索处罚功能。来源原版由用户确认好用；本次改名迁入后的游戏运行另以实际加载/操作记录确认。

---

# 0.2.1 历史修复与资源更新

2026-10-29（Asia/Shanghai）。修复游戏日志确认的0.2.0输入初始化失败：`Marshal.OffsetOf<AtkStage>`在实际Wine CLR无法处理该大型结构，导致TypeInitializationException、停在等待、提交数为0。改为读取实际SDK字段的FieldOffsetAttribute，不调用该结构的marshaler，不写猜测常数。

新增Layout验证4/4分别在ARM64及实际Wine x64 CLR通过，覆盖巨大显式布局、缺字段、非显式布局和宿主六个真实输入字段。完整Mac构建0警告0错误，14套检查464项通过、Memory明确SKIP；Wine15套共487项通过（额外23项自有内存页）。HostCheck解析131个托管类型及实际依赖。独立验证不构造游戏对象或插件、不发送任何键。

最终主DLL SHA-256：`cf72684b515162a5d8b7959e9c5305f9192d2a649e3a236cced72185a2702431`；MVID：`83e93468-ce59-4a4c-a792-9e2032b617db`。原始输出：[Mac](evidence/mac-build-0.2.1.txt)、[Wine](evidence/wine-host-and-tests-0.2.1.txt)。

显示信息同步更新：作者踢嗷嗷；中文简介“狒山词霸！魔光键影自动打字！”；提供英文说明版本。内置image_gen生成银白键帽/金色魔法符文图标，256×256 PNG已由SDK构建流程纳入zip并安装到images/icon.png；原图/提示词保存在assets。包与加载目录逐字节核对。

此次没有更改AFK计时或防任务搜索惩罚逻辑。0.2.1游戏内整词流程仍需新版实际启用确认，不能用独立CLR布局成功冒充已完成一局。历史0.2.0及之前检查保留如下。

---

# 0.2.0 历史构建与功能移植结果

2026-10-29（Asia/Shanghai）。按用户要求移植已在本机确认可用的Key King 1.0.1.5工作流：整词Raw/Evaluated写入、Enter提交、间隔浮动、防暂离、报名/出发/退出。主路径不再依赖profile或逐字校准，旧框架仅保留源码与离线测试。

Mac完整solution Release构建成功，0警告0错误；13套跨平台离线检查共460项通过，Memory明确跳过。Wine Windows x64 CLR的14套检查共483项通过（额外23项为测试进程自有页）。HostCheck独立解析130个托管类型及当前宿主依赖；没有构造插件、服务注入或向游戏发键。

| 新生产路径测试 | Mac | Wine | 范围 |
|---|---|---|---|
| WordFill | 25/25 | 25/25 | 整词阶段、读回、取消、失焦与暂不可读自动等待 |
| KeyChannel | 13/13 | 13/13 | fake窗口消息、单键所有权、分帧释放与失败取消 |
| AutoDuty | 11/11 | 11/11 | 参加/反向提示范围、申请7秒重试调度 |
| 既有10套逻辑/回放 | 411/411 | 411/411 | 原有reader、probe、journal及旧实验协议 |
| Memory自有页 | SKIP | 23/23 | 不读取游戏进程 |

最终主DLL SHA-256：`8d59551c0df5248a24822734d5a9e99f2697a052d43d715fabf4762314b85e4f`；MVID：`4d1b7ba4-22e0-40d3-b36e-369b72fa1221`。原始输出：[Mac](evidence/mac-build-0.2.0.txt)、[Wine](evidence/wine-host-and-tests-0.2.0.txt)。包内主DLL/Core/manifest/deps已逐字节核对一致。

来源Key King由用户实际确认“很好用”，并有[过滤后的来源活动日志](evidence/keyking-working-20261029.txt)。0.1.2自动记录已实际读到7个可见候选词条及无截断/无错误、OwnerNode/OwnerAddon匹配的Raw/Evaluated缓冲。本版复用该数据路径；来源确认和旧读取证据不等于移植版0.2.0已实战通过。

4个文件已按依赖优先、主DLL最后的顺序原子更新到本机原开发插件目录并逐字节核对；旧0.1.2文件和配置备份保留。当前宿主保存的原KeyboundAuto开发路径IsEnabled=false，需重新勾选并保存后启用。0.2.0尚待游戏内加载/启用与实际一局验收，不要求用户再做手工采集。原生Windows游戏、其他国服补丁与国际服仍未验收。程序显示“提交次数”，不把定时冷却、编辑清空或分数变化称为命中ACK。线程内Enter使用来源的SendMessage路径；非窗口线程用PostMessage排队避免同步清理死锁，其游戏接收仍需实际运行确认。

后文保留旧版本记录，当前操作说明以[README](../README.md)及[KeyKing工作流](KEYKING_WORKFLOW.md)为准。

---

# 0.1.2 历史构建与验证结果

2026-10-29（Asia/Shanghai）。Mac原生.NET SDK构建成功，0警告0错误。独立Wine Windows x64 CLR解析最终DLL的104个托管类型及依赖，通过全部434项检查。没有在该检查中实例化插件或向游戏发送按键。

| 测试 | Mac原生 | Wine Windows x64 CLR | 验证范围 |
|---|---|---|---|
| Core | 56/56 | 56/56 | 模拟目标、状态与取消 |
| Input | 50/50 | 50/50 | fake native字符输入边界 |
| Reading | 65/65 | 65/65 | 人工schema/profile |
| Detection | 16/16 | 16/16 | 遍历、解析与预算策略 |
| Diagnostics | 30/30 | 30/30 | 分通道日志、故障筛选、异步保存完成与失败退避 |
| CapturePolicy | 29/29 | 29/29 | 关键事件保留与HUD限流 |
| Observation | 36/36 | 36/36 | 已有真实样本的去标识回放及拒绝条件 |
| InputObservation | 16/16 | 16/16 | 托管DTO/schema，不验证真实输入缓冲 |
| WordAutomation | 62/62 | 62/62 | Mock规范缓冲、整词提交、关联ACK与未决取消 |
| Commit | 51/51 | 51/51 | fake native的VK_RETURN及单次校准门限 |
| Memory | 明确SKIP | 23/23 | 独立测试进程自有分配页 |
| 合计 | 411通过，Memory跳过 | 434/434 | 不等同游戏内接受验证 |

最终插件SHA-256：`97574c0b7c678df41127f9dc0e60394b480075c3e046a0ff494780d20f1c719d`；MVID：`43607fbb-fdd2-4414-af94-473d748c3c4a`。原始输出：[Mac构建](evidence/mac-build-0.1.2.txt)、[Wine检查](evidence/wine-host-and-tests-0.1.2.txt)。

0.1.2新增只读候选词条/输入显示、受界限保护的TextInput RawString/EvaluatedString读取、只读Enter/Esc/Backspace状态、关键记录独立保留，以及正常游玩时每15秒和离开小游戏后自动保存的本机诊断。自动文件只保留12份；既有手动导出不变，不上传数据。自动保存与新缓冲读取仍未在游戏内验收，不要求用户再执行手动采样或导出。

本机游戏日志目前最后确认加载的是0.1.1。0.1.2须在原开发插件路径重新加载后才会生效；复制新DLL不代表游戏已使用新版。0.1.1的实际样本已证明可以读取未截断的KTGEWord可见候选词条和KTGInput编辑显示，记录了一次人工输入/清空/换词/得分增加的关联，不能据此认定程序输入或提交ACK已验证。

整词协议及独立VK_RETURN传输已有实现，但没有实际的`IWordStateReader`与可靠提交反馈适配，尚未接到自动输入开关。Raw/Evaluated缓冲、IsActive候选、文本清空、分数变化或槽位换词均不构成可信玩法ACK。当前仍不是可用的自动打字成品；自动输入默认关闭也符合原任务要求。参见[整词协议完成度](WORD_PROTOCOL.md)。

原生Windows游戏与国际服XIV on Mac仍未测试。后文保留旧版本验证记录，其“仍需完成”描述只作历史记录，当前待办以上述0.1.2说明为准。

---

# 0.1.1 历史构建与实机结论

2026-10-28（Asia/Shanghai）。0.1.1已在Mac原生SDK构建，0警告0错误。Wine Windows x64 CLR依赖检查通过，66个托管类型解析成功；没有实例化新版插件或发送真实输入。

| 测试 | Mac原生 | Wine Windows x64 CLR |
|---|---|---|
| Core | 56/56 | 56/56 |
| Input（fake native） | 50/50 | 50/50 |
| Reading（synthetic） | 65/65 | 65/65 |
| Detection（synthetic traversal/schema） | 16/16 | 16/16 |
| Memory（自有分配页） | 明确SKIP | 23/23 |

新DLL SHA-256：`eb31c5346da0b604b98409f86c4ddb8fc6059e160ff729c49c0628d2a050f6ba`；MVID：`8ebb17d5-a42e-4952-a63c-4d6f0123d2f0`。原始输出：[Mac](evidence/mac-build-0.1.1.txt)、[Wine](evidence/wine-host-and-tests-0.1.1.txt)。打包内容已逐字节核对；新版4个加载文件已复制到本机开发插件目录；22:33:48的[宿主日志](evidence/live-load-0.1.1-20261028.txt)已确认0.1.1实例创建及加载完成。0.1.1专项导出已证实KTGEWord可见词条与KTGInput显示文本不再截断；见[后续分析](LIVE_CAPTURE_011.md)。

0.1.0已实际加载，用户执行了探测和JSON导出；两份导出证明可读取真实KTG生命周期和文字，但目标树被截断且缺少可信身份/提交确认。用户确认输入汉字后按Enter提交。详见[首轮采集](LIVE_CAPTURE_20261028.md)。0.1.1后续实机样本已验证可见词条不截断，但没有证明全部玩法目标、稳定目标身份或提交成功语义。

自动输入、游戏接受程序发送字符、完整一局自动化、原生Windows及国际服仍未验证。没有创建可信profile或将编辑文字长度当作正确输入进度。

---

# 0.1.0 历史构建与验证结果

日期：2026-10-28，Asia/Shanghai。以下结果分别依据本次工具输出、实际宿主日志及用户提供的游戏内截图，未将模拟结果或界面显示视为游戏内自动打字。

| 检查 | Mac原生arm64 | Wine内Windows x64 CLR | 原生Windows游戏 |
|---|---|---|---|
| 完整solution Release编译 | 成功，0警告0错误 | 使用Mac生成的托管DLL | 未测 |
| Core状态机/字符串/取消 | 56/56 | 56/56 | 未测 |
| Input模拟native边界 | 50/50，零真实按键 | 50/50，零真实按键 | 未测 |
| Reader/Profile模拟字段 | 65/65 | 65/65 | 未测 |
| Memory自有页边界 | 明确SKIP，不计通过 | 23/23，只读自有分配页 | 未测 |
| 最终DLL的PE、接口、53个类型与依赖 | Mac不执行x64插件 | 通过 | 未测 |
| Dalamud实例化、服务注入、控制页静态显示 | 不适用（插件在Wine游戏内） | 本机国服Mac/Wine通过 | 未测 |
| 其他三个页面、控件交互、持续运行 | 不适用 | 待实机验证 | 未测 |
| 小游戏目标字段、字符接受、全流程 | 未测 | 未测 | 未测 |

Mac原生SDK10.0.401实际构建了 `net10.0-windows`、x64插件，无需Windows虚拟机，也未添加WindowsDesktop编译依赖。游戏宿主已有WindowsDesktop运行时；独立Wine检查使用它的runtimeconfig。

最终 DLL SHA-256：`cd3a57da5e4416ce638dc672928e0ba45c5cb02bc74f4430027a5c4d8c7d7427`。

打包校验逐字节核对zip中的DLL、Core、manifest、deps与dist一致；清单API15。单项目与solution/x64构建已统一输出目录，避免把早期目录中的DLL误打入包。

已复制最终4个加载文件到 `/Users/twiliminal/.xlcore_cn/devPlugins/KeyboundAuto/` 并逐字节核对。用户随后通过游戏内设置登记路径并启用插件。

## 本机游戏内加载与控制页证据

2026-10-28 21:12:18（+08:00），[过滤后的本插件日志](evidence/live-load-20261028.txt)记录：

- 18.694 开始加载 `KeyboundAuto.dll`。
- 18.764 创建插件实例。
- 18.788 本插件输出 loaded，自动输入 OFF、probe OFF。
- 18.795 完成加载。

[用户提供的游戏内截图](evidence/live-control-window.png)显示主窗口控制页：状态 `IDLE`、Mock 后端、进度 `0/0`、尚无已验证的 `profile.json`、自动输入未勾选。日志证明本次实际构造和服务注入完成，截图证明控制页静态显示。其他三个页面、控件交互、持续运行、UI 探测、目标读取及输入均不由这张截图证明。

## 仍需完成

1. 本机已完成插件构造、服务注入和控制页静态显示；继续验证其他三个 ImGui 页、控件交互、持续运行以及卸载/重载。其他环境首次加载通过 `/xlsettings → Experimental → Dev Plugin Locations` 登记完整 DLL 路径并保存。
2. 进入魔光键影采集开始/输入/切换/重复目标/失败/结算快照，确定真实文字、游戏确认进度、会话、序号与阶段。
3. 基于真实配置校准每种所需字符，检查Windows/Wine的VK_PACKET接受、布局、IME和焦点；无反馈不自动重试。
4. 分别验收国服Windows、国服Mac/Wine、国际服XIV on Mac，记录各自指纹和结果。

详细步骤见 [REAL_CLIENT_TESTS.md](REAL_CLIENT_TESTS.md)、[PROFILE.md](PROFILE.md)。完整本次输出见 [Mac构建](evidence/mac-build.txt) 和 [Wine检查](evidence/wine-host-and-tests.txt)。原有游戏/启动器完整日志保持在原位置，没有裁剪或覆盖；未复制其中的个人或第三方内容到交付包。

## 本次暂存与重载状态

0.1.2的4个加载文件已按依赖优先、主DLL最后的顺序原子替换到原开发目录，并逐字节核对；0.1.1原安装文件已备份。宿主配置显示KeyboundAuto自动重载开启；已分别通过Mac和Wine内Windows CLR更新主DLL的LastWrite时间，文件内容哈希不变，但截至本次核验没有0.1.2加载日志。因此仍需在游戏内执行`/xldisableplugin KeyboundAuto`、`/xlenableplugin KeyboundAuto`完成常规重载；无需再做采样或导出。
