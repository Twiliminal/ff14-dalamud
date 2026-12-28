# Mac 国服插件兼容补丁 1.0.0

适用于卫月 API 15。本工具在独立目录生成补丁，只接受已核对的原版依赖文件。插件版本相同但依赖文件不匹配时也会停止。

| 插件 | 要替换的文件 | 处理内容 |
|---|---|---|
| BOCCHI 5.1.0.1 和 5.1.0.2 | `Pictomancy.dll` | 预编译原描边着色器，保留营地巡逻补丁 |
| 国服 ICE 1.0.0.7000 | `Pictomancy.dll` | 使用 ICE 自带版本生成独立文件 |
| GlamourLog 15.81 | `clib.dll` | 遇到无法识别的国服语言标记时读取客户端副本原名，继续建立来源筛选索引 |

## 构建

使用 .NET 10 SDK、x64 .NET 10 运行时及本机卫月库。将 `DALAMUD_HOME` 设为包含 `Dalamud.dll` 和 `Mono.Cecil.dll` 的目录，`DOTNET_X64` 设为 x64 版 `dotnet` 的绝对路径。下列三个插件目录变量指向解压后的完整插件。每次使用新的输出目录，不需要的插件用 `-` 占位。

```bash
export DALAMUD_HOME DOTNET_X64
stage=$(mktemp -d)
./build.sh "$stage/output" "$BOCCHI_DIR" "$ICE_DIR" "$GLAMOURLOG_DIR"
```

生成描边补丁需要本机 XIVLauncherCN 的 Wine、DXMT、Windows .NET 10 及桌面运行时中的 `D3DCompiler_47_cor3.dll`。默认使用 `~/.xlcore_cn` 和 WindowsDesktop 10.0.1。可用 `XL_ROOT` 和 `D3D_COMPILER` 指定对应绝对路径。工具在输出目录新建 Wine 环境，保留 `mscoree`，不使用游戏的 Wine 前缀。只修 GlamourLog 时不启动 Wine。

编译阶段读取原插件中的着色器，验证 D3D11 创建和绑定。已有这一步完整产物时可设置 `STROKE_DIR` 指向含三组 `.cso` 和 `.source` 的目录。补丁工具校验源代码、字节码及输入 DLL，再比较修改前后的方法并执行 x64 JIT 测试。任一步失败都不生成 `ready` 目录。

## 安装和还原

备份对应插件目录。空闲时仅停用目标插件，将 `output/ready/插件名/` 内的一个 DLL 放回同名插件目录，再启用。两个 `Pictomancy.dll` 不能互换。保留主插件文件、配置、卫月库和游戏文件。回退时停用该插件，还原原文件后再启用。

检查日志是否再次出现 `Failed to compile stroke shader` 或 `CatalogService catalog build`。在游戏中检查描边和副本来源筛选。上游更新依赖后要重新核对，不能继续覆盖旧补丁。
