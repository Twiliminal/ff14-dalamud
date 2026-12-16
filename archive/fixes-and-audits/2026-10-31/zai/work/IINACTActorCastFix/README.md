# IINACT ActorCastExtra 国服旋转字段兼容修复

仅适用于 IINACT 2.10.3.11 内的原始 `OverlayPlugin.Core.dll`：

`e69953dd9a6e6dca89918d4b576a1cf45081a03ec71bb9f645d10cfd3b5b4624`

当前 CN 官方发布包与已安装二进制完全相同，重新覆盖同一发布包不会消除此问题。Machina 国服 ActorCast 的 Rotation 字段仍为 Single，而国际服为 UInt16；OverlayPlugin 的通用 `Get<T>` 只执行拆箱，国服调用 `Get<UInt16>` 因而抛 InvalidCastException。

修复只改 ActorCastExtraPacket.ToString 的 Rotation 读取：Get<object> 后调用同类型新增的 private helper。UInt16 直接保留，Single 取原始位模式低 16 位，其余类型显式报错。没有删除处理器，没有改通用 Get<T>、其他网络解析、触发器或配置。

补丁工具严格检查源 SHA256、输入输出路径分离，写出后验证 1925 个原方法仅 1 个方法体改变、只新增 1 个 helper；既有类型/成员元数据、嵌入资源、程序集引用、portable PDB 序列点及局部名称均保留。未引入 System.Private.CoreLib 引用。

## 复现

工具需要 .NET 10 SDK 与 Dalamud 的 Mono.Cecil.dll，源 DLL 同目录应有原 PDB。

```bash
export DALAMUD_HOME='/Users/twiliminal/.xlcore_cn/dalamud/Hooks/15.0.3.8'
sdk='/Users/twiliminal/Documents/Codex/2026-10-01/referenced-chatgpt-conversation-this-is-an-2/work/dotnet-sdk/dotnet'
source_dir='/Users/twiliminal/.xlcore_cn/installedPlugins/IINACT/2.10.3.11'
"$sdk" run --project work/IINACTActorCastFix/Patcher.csproj -c Release -- "$source_dir/OverlayPlugin.Core.dll" work/IINACTActorCastFix/patched/OverlayPlugin.Core.dll
"$sdk" build work/IINACTActorCastFix/Tests/Tests.csproj -c Release
```

原始 DLL 标记 AMD64，ARM64 CLR 不能加载。真实 DLL 回归使用官方 macOS x64 .NET 10.0.12 runtime，经 Rosetta 运行；没有修改原始或补丁的 PE 架构，也没有替换任何游戏环境：

```bash
runtime='work/act-audit-20261110/dotnet-runtime-x64/dotnet'
arch -x86_64 "$runtime" work/IINACTActorCastFix/Tests/bin/Release/net10.0/Tests.dll "$source_dir/OverlayPlugin.Core.dll" work/IINACTActorCastFix/patched/OverlayPlugin.Core.dll "$source_dir"
```

`Tests/TEST-RESULTS.txt` 为实际原 DLL 与序列化补丁 DLL 的测试结果：7 组、131305 次断言。覆盖原 CN 异常复现、全部 65536 个 UInt16 航向原输出不变、全部 65536 个 CN float 低字等价、真实错误包旋转位样本和不同坐标、特殊浮点位型、非法类型、不同系统文化下的固定输出格式。静态验证及脱机调用不等于游戏内验收。

## 自动更新边界

已反编译核对当前 IINACT.Plugin 构造器、FetchDependencies.GetFfxivPlugin、Patcher 与 Costura。当前国服初始化更新分支仅下载 FFXIV_ACT_Plugin.dll，解出以 FFXIV_ACT_ 命名的资源 DLL，并修补主解析/Logfile/Memory；没有重写 OverlayPlugin.Core.dll。卫月显式重新安装或更新整套 IINACT 仍会覆盖本地修复，应重新核对源版本，不能强行套用本工具到新哈希。

本目录仅生成暂存候选及回归资料，未自行部署。部署及回退由主代理完成；配套复制 DLL 和 PDB。
