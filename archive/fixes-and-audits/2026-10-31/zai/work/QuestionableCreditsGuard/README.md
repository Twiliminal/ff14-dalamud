# Questionable 片尾字幕原生 Update 空指针保护

组件版本：0.1.0，程序集 ABI：0.1.0.0。此 DLL 由 Questionable 宿主加载，不单独登记为卫月插件。

本实现保留原版主线插件的字幕跳过回调、普通对话、动画跳过、任务、副本和战斗逻辑。此前临时让三个字幕处理器直接返回的方案未用于最终宿主；最终宿主必须由原版 Questionable 生成，并逐方法核对原始字幕控制器未被修改。

## 保护范围

已确认的国服客户端两次在 `CreditStaff` 字幕资源实现的 Update 内发生 `C0000005`：全局字幕数据对象已为空，原代码仍读取对象 `+0x40`。空指针路径存在于状态 1 和 2。

保护组件使用卫月官方 `IAddonLifecycle` 的全局 `PreUpdate` 事件。窗口内部名称与 ULD 资源名称不一定相同，因此先通过原虚表未被改写的第 46 项资源加载函数确认唯一的 `CreditStaff` 类型；其他类型只经过身份检查，不会被阻止。卫月接管后的第 43 项不能用于原生 Update 地址比较。

只有以下条件同时成立，才调用公开的 `AddonArgs.PreventOriginal()`，跳过当前这一次不安全的原生 Update：

- 窗口的第 46 项精确匹配已验证的 CreditStaff 资源加载函数；
- 原生 `Flags1A1` 的 bit0 置位；
- `addon+0x238` 的状态为 1 或 2；
- 从已验证全局地址现场读取的字幕数据对象为空。

不采用额外的 `IsVisible` / `IsReady` 条件，因为它们不等于原生分支条件。状态 0、3、4及其他状态、正常数据就绪场景、其他类型窗口均保留原 Update。独立的 OnSetup 初始化和其他生命周期事件没有被禁止；数据重新就绪后，下次 Update 自动继续。

组件不调用原生关闭或回调、不写游戏原生内存、不修改 EXE、不新增汇编补丁；不保存跨帧的界面或数据对象指针。仅保存已验证模块中的静态地址以及用于限频日志的数值。预防命中日志首条及其后约每 15 秒输出一次，不包含对话内容。

## 版本与地址验证

初始化使用实际卫月 API15 `ISigScanner.GetStaticAddressFromSig`，先验证签名、模块区段、当前国服 RVA、原生 Update 前缀、出错指令和 `CreditStaff` 资源名，才读取静态对象指针。全局签名为 19 字节，资源加载函数签名为 21 字节。

不支持的客户端不会进行猜测性读取。初始化失败会记录警告，保留原 Questionable 功能；这时不能称保护已经生效，必须检查启动日志中的 `QuestionableCreditsGuard 0.1.0 active`。

## 卸载和验证

宿主仅修改构造函数和 DisposeAsync 包装方法：构造时挂载保护；卸载时先等待原 Questionable 的异步释放完成，再在 finally 中释放保护。清理失败不会覆盖原来的成功、异常或取消结果。

离线验证包括实际策略与异步生命周期测试，以及链接实际 Guard 回调、使用哨兵原生缓冲区的测试；验证错误类型不被阻止、危险状态才被阻止、恢复后放行、日志限频以及没有原生内存写入。见 `Tests/TEST-RESULTS.txt` 和 `Tests/Native/TEST-RESULTS.txt`。

构建需要 .NET 10 SDK 与当前卫月目录：

```bash
export DALAMUD_HOME="/path/to/dalamud/Hooks/15.0.3.8"
dotnet build QuestionableCreditsGuard.csproj -c Release
```

游戏内还需复测发生过崩溃的片尾字幕；离线检查不能保证所有插件组合或所有未来客户端版本绝无崩溃。
