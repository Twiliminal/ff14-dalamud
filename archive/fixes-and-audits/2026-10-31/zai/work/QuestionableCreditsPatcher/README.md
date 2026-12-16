# Questionable 片尾字幕自动关闭崩溃缓解补丁

本地补丁标记：`credits-postsetup-native-close-mitigation-20261102`。
适用原版 Questionable：`15.756.3.2402`，原 DLL SHA-256：
`3a9de82e2a0e85966fbd84c73d2e2d4c7993314c31fde6ee07088620738238bf`。

两次崩溃均为游戏 UI 更新中的原生访问冲突 `C0000005`，位置 `ffxiv_dx11.exe+1137E52`，此前均出现 Questionable 的 `Closing Credits sequence`。原控制器在 `CreditScroll` / `Credit` / `CreditPlayer` 的 `PostSetup` 里立即调用原生回调或关闭界面，且不受“不跳过动画或对话”设置约束。本补丁移除这一可疑触发路径，供后续游戏内验证；不把离线校验称为已经证实全部崩溃原因。

仅将以下三个私有处理方法改为直接返回：

- `CreditsController.CreditScrollPostSetup`
- `CreditsController.CreditPostSetup`
- `CreditsController.CreditPlayerPostSetup`

不添加延迟原生点击、不保存界面指针、不增加第三方依赖。主线步骤、普通对话、动画跳过、任务交接、战斗与副本逻辑不变。片尾字幕如停住，请用游戏原生按键手动跳过或正常播放完成。

## 生成补丁

需要 .NET 10 SDK 和当前卫月目录内的 `Mono.Cecil.dll`：

```bash
export DALAMUD_HOME="/path/to/dalamud/Hooks/15.0.3.8"
dotnet run --project Patcher.csproj -c Release -- "/path/to/original/Questionable.dll" "/path/to/patched/Questionable.dll"
```

也可通过 MSBuild 的 `CecilPath` 指定 Cecil 文件。输入文件必须为上述已审查的版本；程序拒绝不同指纹、签名程序集、意外的方法结构或覆盖原输入。生成文件与原输入须放在不同路径。

## 校验结果

- Release 构建：零警告、零错误。
- 7152 个方法中仅修改上述 3 个处理器；其余 7149 个方法体及构造、释放方法保持不变。
- 类型、字段、方法签名、程序集引用、版本保持不变。
- 已序列化的三个方法体均仅有 `ret`，无局部变量、异常处理、原生调用或陈旧的处理器序列点。
- 原嵌入式 PDB 保留；仅清除这三个方法的调试序列点。
- 错误输入指纹与同输入输出路径均被拒绝；原文件保持不变，拒绝场景未创建输出。
- 补丁 SHA-256：`8fa07a7c030ca5207f3f1aa98c48025b002ff362d112798f0a74ddc516d663dd`。

校验报告见 `patch-report.json` 与 `validation.json`。上述校验没有运行游戏；仍须在原先的片尾字幕场景复测。

## 安装与回退

先备份对应的原 `Questionable.dll`，仅替换这个文件，保留所有配置和依赖。游戏正常运行时停用并重载 Questionable 即可加载；若游戏已经崩溃，则在替换后正常重新启动游戏。无需登记新的插件。

回退时停用 Questionable，将备份的原 `Questionable.dll` 放回同一目录，再重新加载。不要用已修补文件作为补丁生成器的原输入。
